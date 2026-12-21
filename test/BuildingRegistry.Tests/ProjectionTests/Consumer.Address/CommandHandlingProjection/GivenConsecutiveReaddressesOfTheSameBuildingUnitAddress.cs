namespace BuildingRegistry.Tests.ProjectionTests.Consumer.Address.CommandHandlingProjection
{
    using System;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using Api.BackOffice.Abstractions;
    using Autofac;
    using AutoFixture;
    using Be.Vlaanderen.Basisregisters.GrAr.Contracts.AddressRegistry;
    using Be.Vlaanderen.Basisregisters.GrAr.Provenance;
    using Be.Vlaanderen.Basisregisters.ProjectionHandling.Connector;
    using Building;
    using Building.Commands;
    using BuildingRegistry.Consumer.Address.Projections;
    using FluentAssertions;
    using Microsoft.EntityFrameworkCore;
    using Microsoft.Extensions.Logging.Abstractions;
    using Moq;
    using NodaTime;
    using Tests.BackOffice;
    using Xunit;
    using Xunit.Abstractions;
    using AddressStatus = BuildingRegistry.Consumer.Address.AddressStatus;
    using Provenance = Be.Vlaanderen.Basisregisters.GrAr.Contracts.Common.Provenance;

    /// <summary>
    /// A building unit should follow every readdress in a chain A → B → C → D.
    ///
    /// Unlike <see cref="CommandHandlingKafkaProjectionTests"/>, which mocks both the command handler and
    /// <see cref="IBuildings"/>, this test runs the real command pipeline on an in-memory event store and gives
    /// the projection the root container, as ConsumerAddress does in production.
    ///
    /// The consumer used to read the building back after each readdress through one IBuildings for its whole
    /// lifetime. That repository's unit of work returned the building as first read, so after B → C the
    /// backoffice relations kept B instead of C, and C → D found no building unit to readdress.
    /// </summary>
    public sealed class GivenConsecutiveReaddressesOfTheSameBuildingUnitAddress : BuildingRegistryTest
    {
        private const int AddressA = 100;
        private const int AddressB = 200;
        private const int AddressC = 300;
        private const int AddressD = 400;

        private readonly FakeBackOfficeContext _backOfficeContext;

        public GivenConsecutiveReaddressesOfTheSameBuildingUnitAddress(ITestOutputHelper testOutputHelper)
            : base(testOutputHelper)
        {
            _backOfficeContext = new FakeBackOfficeContextFactory(dontDispose: true).CreateDbContext([]);
        }

        [Fact]
        public async Task ThenBuildingUnitFollowsEveryReaddress()
        {
            // Arrange: a building unit with address A, in the event store and in the backoffice relations.
            var buildingPersistentLocalId = Fixture.Create<BuildingPersistentLocalId>();
            var buildingUnitPersistentLocalId = Fixture.Create<BuildingUnitPersistentLocalId>();

            DispatchArrangeCommand(new PlanBuilding(
                buildingPersistentLocalId,
                Fixture.Create<ExtendedWkbGeometry>(),
                Fixture.Create<Be.Vlaanderen.Basisregisters.GrAr.Provenance.Provenance>()));
            DispatchArrangeCommand(new PlanBuildingUnit(
                buildingPersistentLocalId,
                buildingUnitPersistentLocalId,
                BuildingUnitPositionGeometryMethod.DerivedFromObject,
                null,
                BuildingUnitFunction.Unknown,
                false,
                Fixture.Create<Be.Vlaanderen.Basisregisters.GrAr.Provenance.Provenance>()));

            // Only exists once the container is built, which the first dispatch does.
            FakeConsumerAddressContext.AddAddress(new AddressPersistentLocalId(AddressA), AddressStatus.Current);
            DispatchArrangeCommand(new AttachAddressToBuildingUnit(
                buildingPersistentLocalId,
                buildingUnitPersistentLocalId,
                new AddressPersistentLocalId(AddressA),
                Fixture.Create<Be.Vlaanderen.Basisregisters.GrAr.Provenance.Provenance>()));

            _backOfficeContext.BuildingUnitAddressRelation.Add(
                new BuildingUnitAddressRelation(buildingPersistentLocalId, buildingUnitPersistentLocalId, AddressA));
            await _backOfficeContext.SaveChangesAsync();

            var backOfficeContextFactory = new Mock<IDbContextFactory<BackOfficeContext>>();
            backOfficeContextFactory
                .Setup(x => x.CreateDbContextAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(_backOfficeContext);

            // As in ConsumerAddress: the projection gets the consumer's long-lived (here: root) scope.
            var projection = new CommandHandlingKafkaProjection(backOfficeContextFactory.Object, Container);
            var projector = new ConnectedProjector<CommandHandler>(Resolve.WhenEqualToHandlerMessageType(projection.Handlers));
            var commandHandler = new DispatchingCommandHandler(Container);

            // Act: three separate readdresses, A → B, B → C, C → D, each in its own message.
            var now = SystemClock.Instance.GetCurrentInstant();
            await projector.ProjectAsync(commandHandler, Readdress(AddressA, AddressB, now), CancellationToken.None);
            await projector.ProjectAsync(commandHandler, Readdress(AddressB, AddressC, now.Plus(Duration.FromMinutes(1))), CancellationToken.None);
            await projector.ProjectAsync(commandHandler, Readdress(AddressC, AddressD, now.Plus(Duration.FromMinutes(2))), CancellationToken.None);

            // Assert: read the aggregate in a fresh scope, so nothing comes from the consumer's cache.
            await using var assertScope = Container.BeginLifetimeScope();
            var building = await assertScope.Resolve<IBuildings>()
                .GetAsync(new BuildingStreamId(buildingPersistentLocalId), CancellationToken.None);
            var buildingUnit = building.BuildingUnits.Single(x => x.BuildingUnitPersistentLocalId == buildingUnitPersistentLocalId);

            buildingUnit.AddressPersistentLocalIds
                .Select(x => (int)x)
                .Should().BeEquivalentTo(
                    new[] { AddressD },
                    "the building unit should follow A → B → C → D, so the event store should hold a readdress for C → D");

            _backOfficeContext.BuildingUnitAddressRelation
                .Where(x => x.BuildingUnitPersistentLocalId == (int)buildingUnitPersistentLocalId)
                .Select(x => x.AddressPersistentLocalId)
                .ToList()
                .Should().BeEquivalentTo(
                    new[] { AddressD },
                    "the backoffice relations should stay in step with the aggregate after every readdress");
        }

        private StreetNameWasReaddressed Readdress(int source, int destination, Instant timestamp)
            => new StreetNameWasReaddressed(
                Fixture.Create<int>(),
                [
                    new AddressHouseNumberReaddressedData(
                        destination,
                        // Only source and destination matter to this projection; the rest is filler.
                        new ReaddressedAddressData(
                            source,
                            destination,
                            true,
                            "Current",
                            Fixture.Create<string>(),
                            Fixture.Create<string>(),
                            Fixture.Create<string>(),
                            Fixture.Create<string>(),
                            Fixture.Create<string>(),
                            Fixture.Create<string>(),
                            true),
                        [])
                ],
                new Provenance(
                    timestamp.ToString(),
                    Application.AddressRegistry.ToString(),
                    Modification.Update.ToString(),
                    Organisation.Aiv.ToString(),
                    "readdress"));

        /// <summary>
        /// The production CommandHandler, except that HandleIdempotent dispatches through the plain command
        /// handler resolver, because the test container has no idempotency store. Each command still runs in a
        /// new lifetime scope, as in production.
        /// </summary>
        private sealed class DispatchingCommandHandler : CommandHandler
        {
            public DispatchingCommandHandler(ILifetimeScope container)
                : base(container, new NullLoggerFactory())
            { }

            public override Task HandleIdempotent<T>(T command, CancellationToken cancellationToken)
                => Handle(command, cancellationToken);
        }
    }
}
