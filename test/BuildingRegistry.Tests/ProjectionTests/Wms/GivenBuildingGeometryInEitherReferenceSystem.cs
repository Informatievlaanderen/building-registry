namespace BuildingRegistry.Tests.ProjectionTests.Wms
{
    using System.Collections.Generic;
    using System.Threading.Tasks;
    using AutoFixture;
    using Be.Vlaanderen.Basisregisters.GrAr.Common.NetTopology;
    using Be.Vlaanderen.Basisregisters.GrAr.Provenance;
    using Be.Vlaanderen.Basisregisters.ProjectionHandling.SqlStreamStore;
    using Building;
    using Building.Events;
    using FluentAssertions;
    using Tests.Legacy.Autofixture;
    using NetTopologySuite.Geometries;
    using NetTopologySuite.IO;
    using Projections.Wms.BuildingV3;
    using Projections.Wms.BuildingV4;
    using Xunit;
    using Envelope = Be.Vlaanderen.Basisregisters.ProjectionHandling.SqlStreamStore.Envelope;

    /// <summary>The same physical building outline, in both reference systems.</summary>
    public static class BuildingGeometryInEitherReferenceSystem
    {
        public const string Lambert72Polygon =
            "POLYGON ((141298.83 185196.04, 141294.8 185190.2, 141296.81 185188.78, 141295.24 185186.53, 141296.28 185185.73, 141294.88 185183.82, 141296.85 185182.34, 141298.27 185184.31, 141298.48 185184.18, 141304.05 185192.12, 141298.83 185196.04))";

        public const string Lambert2008Polygon =
            "POLYGON ((641296.8 685195.4, 641292.77 685189.56, 641294.78 685188.14, 641293.21 685185.89, 641294.25 685185.09, 641292.85 685183.18, 641294.82 685181.7, 641296.24 685183.67, 641296.45 685183.54, 641302.02 685191.48, 641296.8 685195.4))";

        public const int BuildingPersistentLocalId = 1;

        public static Envelope<BuildingWasPlannedV2> BuildingWasPlanned(string wkt, int srid)
            => BuildingWasPlanned(GeometryHelper.CreateEwkbFromWkt(wkt, srid));

        public static Envelope<BuildingWasPlannedV2> BuildingWasPlanned(ExtendedWkbGeometry extendedWkbGeometry)
        {
            var fixture = new Fixture();
            fixture.Customize(new InfrastructureCustomization());

            var @event = new BuildingWasPlannedV2(
                new BuildingPersistentLocalId(BuildingPersistentLocalId),
                extendedWkbGeometry);
            ((ISetProvenance)@event).SetProvenance(fixture.Create<Provenance>());

            return new Envelope<BuildingWasPlannedV2>(new Envelope(@event, new Dictionary<string, object>()));
        }

        /// <summary>
        /// Building 6569506's Lambert 2008 outline: a ring touching itself to form a hole. See
        /// <see cref="GeometryHelper.SelfTouchingPolygonLambert2008Ewkb"/>.
        /// </summary>
        public static ExtendedWkbGeometry SelfTouchingLambert2008()
            => new(GeometryHelper.SelfTouchingPolygonLambert2008Ewkb);

        public static ExtendedWkbGeometry SelfTouchingLambert72()
            => ExtendedWkbGeometry.Create(GeometryHelper.SelfTouchingPolygon);

        /// <summary>
        /// WMS stores plain WKB, which carries no SRID: the reference system is the one the table's
        /// CalculatedGeometry computed column stamps on it. This reads the bytes back the way that column
        /// does, so the assertion is about what the geoserver ends up serving. See ADR 0005.
        /// </summary>
        public static Geometry ReadAsStoredByTheComputedColumn(byte[] wkb, int computedColumnSrid)
        {
            var geometry = new WKBReader().Read(wkb);
            geometry.SRID = computedColumnSrid;

            return geometry;
        }
    }

    /// <summary>
    /// Version 3 stores Lambert 72 whatever the event store persists, so its table, spatial index and
    /// views stay single-SRID through the conversion. See ADR 0005.
    /// </summary>
    public class GivenBuildingGeometryInEitherReferenceSystemV3 : BuildingWmsProjectionTest<BuildingV3Projections>
    {
        [Theory]
        [InlineData(SystemReferenceId.SridLambert72, BuildingGeometryInEitherReferenceSystem.Lambert72Polygon)]
        [InlineData(SystemReferenceId.SridLambert2008, BuildingGeometryInEitherReferenceSystem.Lambert2008Polygon)]
        public async Task ThenTheGeometryIsStoredInLambert72(int eventSrid, string eventPolygon)
        {
            await Sut
                .Given(BuildingGeometryInEitherReferenceSystem.BuildingWasPlanned(eventPolygon, eventSrid))
                .Then(async ct =>
                {
                    var building = await ct.BuildingsV3.FindAsync(BuildingGeometryInEitherReferenceSystem.BuildingPersistentLocalId);

                    building.Should().NotBeNull();
                    var geometry = BuildingGeometryInEitherReferenceSystem.ReadAsStoredByTheComputedColumn(building!.Geometry!, SystemReferenceId.SridLambert72);

                    geometry.SRID.Should().Be(SystemReferenceId.SridLambert72);

                    // The same physical outline whichever system it arrived in. Approximately, not exactly:
                    // a transformed polygon is stored at the precision the transform produces rather than
                    // rounded, so an outline that came in as Lambert 2008 lands within the transform's
                    // accuracy of one that came in as Lambert 72.
                    geometry.Coordinates[0].X.Should().BeApproximately(141298.83, 0.01);
                    geometry.Coordinates[0].Y.Should().BeApproximately(185196.04, 0.01);
                });
        }

        /// <summary>
        /// A self-touching outline is OGC-invalid but a valid building outline, and has to be transformed
        /// like any other rather than stored with its Lambert 2008 coordinates (building 6569506).
        /// </summary>
        [Fact]
        public async Task WithSelfTouchingLambert2008Outline_ThenItIsStoredInLambert72()
        {
            await Sut
                .Given(BuildingGeometryInEitherReferenceSystem.BuildingWasPlanned(BuildingGeometryInEitherReferenceSystem.SelfTouchingLambert2008()))
                .Then(async ct =>
                {
                    var building = await ct.BuildingsV3.FindAsync(BuildingGeometryInEitherReferenceSystem.BuildingPersistentLocalId);

                    building.Should().NotBeNull();
                    var geometry = BuildingGeometryInEitherReferenceSystem.ReadAsStoredByTheComputedColumn(building!.Geometry!, SystemReferenceId.SridLambert72);

                    geometry.Coordinates[0].X.Should().BeApproximately(125092.22, 0.01);
                    geometry.Coordinates[0].Y.Should().BeApproximately(187513.69, 0.01);
                });
        }

        protected override BuildingV3Projections CreateProjection() => new BuildingV3Projections();
    }

    /// <summary>
    /// Version 4 is the same table one reference system further along: Lambert 2008, whatever the event
    /// store persists. See ADR 0005.
    /// </summary>
    public class GivenBuildingGeometryInEitherReferenceSystemV4 : BuildingWmsProjectionTest<BuildingV4Projections>
    {
        [Theory]
        [InlineData(SystemReferenceId.SridLambert72, BuildingGeometryInEitherReferenceSystem.Lambert72Polygon)]
        [InlineData(SystemReferenceId.SridLambert2008, BuildingGeometryInEitherReferenceSystem.Lambert2008Polygon)]
        public async Task ThenTheGeometryIsStoredInLambert2008(int eventSrid, string eventPolygon)
        {
            await Sut
                .Given(BuildingGeometryInEitherReferenceSystem.BuildingWasPlanned(eventPolygon, eventSrid))
                .Then(async ct =>
                {
                    var building = await ct.BuildingsV4.FindAsync(BuildingGeometryInEitherReferenceSystem.BuildingPersistentLocalId);

                    building.Should().NotBeNull();
                    var geometry = BuildingGeometryInEitherReferenceSystem.ReadAsStoredByTheComputedColumn(building!.Geometry!, SystemReferenceId.SridLambert2008);

                    geometry.SRID.Should().Be(SystemReferenceId.SridLambert2008);

                    geometry.Coordinates[0].X.Should().BeApproximately(641296.8, 0.01);
                    geometry.Coordinates[0].Y.Should().BeApproximately(685195.4, 0.01);
                });
        }

        /// <summary>
        /// The other direction of the self-touching case: a Lambert 72 outline whose ring touches itself to
        /// form a hole has to land in Lambert 2008 as well.
        /// </summary>
        [Fact]
        public async Task WithSelfTouchingLambert72Outline_ThenItIsStoredInLambert2008()
        {
            var expected = GeometryHelper.SelfTouchingPolygon.ToReferenceSystem(SystemReferenceId.SridLambert2008).Coordinates[0];

            await Sut
                .Given(BuildingGeometryInEitherReferenceSystem.BuildingWasPlanned(BuildingGeometryInEitherReferenceSystem.SelfTouchingLambert72()))
                .Then(async ct =>
                {
                    var building = await ct.BuildingsV4.FindAsync(BuildingGeometryInEitherReferenceSystem.BuildingPersistentLocalId);

                    building.Should().NotBeNull();
                    var geometry = BuildingGeometryInEitherReferenceSystem.ReadAsStoredByTheComputedColumn(building!.Geometry!, SystemReferenceId.SridLambert2008);

                    geometry.Coordinates[0].X.Should().BeApproximately(expected.X, 0.01);
                    geometry.Coordinates[0].Y.Should().BeApproximately(expected.Y, 0.01);
                });
        }

        protected override BuildingV4Projections CreateProjection() => new BuildingV4Projections();
    }
}
