using Microsoft.EntityFrameworkCore.Migrations;

using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace F1Server.Db.PostgreSqlMigrations.Migrations;

/// <inheritdoc />
public partial class Update19 : Migration
{
    #region Migration

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(name: "TrackShapes",
                                     columns: table => new
                                                       {
                                                           Id = table.Column<long>(type: "bigint", nullable: false)
                                                                     .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                                                           TrackId = table.Column<long>(type: "bigint", nullable: false),
                                                           GameVersionId = table.Column<long>(type: "bigint", nullable: false),
                                                           TrackLength = table.Column<int>(type: "integer", nullable: false),
                                                           PointSpacing = table.Column<float>(type: "real", nullable: false),
                                                           SampleCount = table.Column<int>(type: "integer", nullable: false),
                                                           CreationTimestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                                                       },
                                     constraints: table =>
                                                  {
                                                      table.PrimaryKey("PK_TrackShapes", x => x.Id);
                                                      table.ForeignKey(name: "FK_TrackShapes_GameVersions_GameVersionId",
                                                                       column: x => x.GameVersionId,
                                                                       principalTable: "GameVersions",
                                                                       principalColumn: "Id");
                                                      table.ForeignKey(name: "FK_TrackShapes_Tracks_TrackId",
                                                                       column: x => x.TrackId,
                                                                       principalTable: "Tracks",
                                                                       principalColumn: "Id");
                                                  },
                                     comment: "TrackShapes table containing the track outline learned from the car positions of a game version.");

        migrationBuilder.CreateTable(name: "TrackShapePoints",
                                     columns: table => new
                                                       {
                                                           Id = table.Column<long>(type: "bigint", nullable: false)
                                                                     .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                                                           TrackShapeId = table.Column<long>(type: "bigint", nullable: false),
                                                           PointIndex = table.Column<int>(type: "integer", nullable: false),
                                                           LapDistance = table.Column<float>(type: "real", nullable: false),
                                                           PositionX = table.Column<float>(type: "real", nullable: false),
                                                           PositionY = table.Column<float>(type: "real", nullable: false),
                                                           PositionZ = table.Column<float>(type: "real", nullable: false)
                                                       },
                                     constraints: table =>
                                                  {
                                                      table.PrimaryKey("PK_TrackShapePoints", x => x.Id);
                                                      table.ForeignKey(name: "FK_TrackShapePoints_TrackShapes_TrackShapeId",
                                                                       column: x => x.TrackShapeId,
                                                                       principalTable: "TrackShapes",
                                                                       principalColumn: "Id",
                                                                       onDelete: ReferentialAction.Cascade);
                                                  },
                                     comment: "TrackShapePoints table containing the points of a learned track outline in world coordinates.");

        migrationBuilder.CreateIndex(name: "IX_TrackShapePoints_TrackShapeId_PointIndex",
                                     table: "TrackShapePoints",
                                     columns: new[] { "TrackShapeId", "PointIndex" },
                                     unique: true);

        migrationBuilder.CreateIndex(name: "IX_TrackShapes_GameVersionId",
                                     table: "TrackShapes",
                                     column: "GameVersionId");

        migrationBuilder.CreateIndex(name: "IX_TrackShapes_TrackId_GameVersionId",
                                     table: "TrackShapes",
                                     columns: new[] { "TrackId", "GameVersionId" },
                                     unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "TrackShapePoints");

        migrationBuilder.DropTable(name: "TrackShapes");
    }

    #endregion // Migration
}