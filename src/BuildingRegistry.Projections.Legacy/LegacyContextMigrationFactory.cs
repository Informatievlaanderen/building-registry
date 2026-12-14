namespace BuildingRegistry.Projections.Legacy
{
    using System;
    using Be.Vlaanderen.Basisregisters.ProjectionHandling.Runner.SqlServer;
    using Infrastructure;
    using Microsoft.EntityFrameworkCore;
    using Microsoft.EntityFrameworkCore.Infrastructure;

    public class LegacyContextMigrationFactory : SqlServerRunnerDbContextMigrationFactory<LegacyContext>
    {
        public LegacyContextMigrationFactory()
            : base("LegacyProjectionsAdmin", HistoryConfiguration)
        { }

        private static MigrationHistoryConfiguration HistoryConfiguration =>
            new MigrationHistoryConfiguration
            {
                Schema = Schema.Legacy,
                Table = MigrationTables.Legacy
            };

        protected override LegacyContext CreateContext(DbContextOptions<LegacyContext> migrationContextOptions)
            => new LegacyContext(migrationContextOptions);

        protected override void ConfigureSqlServerOptions(SqlServerDbContextOptionsBuilder sqlServerOptions)
        {
            base.ConfigureSqlServerOptions(sqlServerOptions);
            sqlServerOptions.UseNetTopologySuite();

            // AddMissingLambert2008 adds a persisted computed column, which writes every row of
            // BuildingDetailsV2; the default 30 s is not enough for that table.
            sqlServerOptions.CommandTimeout((int)TimeSpan.FromMinutes(10).TotalSeconds);
        }
    }
}
