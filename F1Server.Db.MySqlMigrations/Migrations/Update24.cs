using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace F1Server.Db.MySqlMigrations.Migrations;

/// <inheritdoc />
public partial class Update24 : Migration
{
    #region Migration

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(name: "TrackShapes",
                                     columns: table => new
                                                       {
                                                           Id = table.Column<long>(type: "bigint", nullable: false)
                                                                     .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                                                           TrackId = table.Column<long>(type: "bigint", nullable: false),
                                                           GameVersionId = table.Column<long>(type: "bigint", nullable: false),
                                                           TrackLength = table.Column<int>(type: "int", nullable: false),
                                                           PointSpacing = table.Column<float>(type: "float", nullable: false),
                                                           SampleCount = table.Column<int>(type: "int", nullable: false),
                                                           CreationTimestamp = table.Column<DateTime>(type: "datetime(6)", nullable: false)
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
                                     comment: "TrackShapes table containing the track outline learned from the car positions of a game version.")
                        .Annotation("MySql:CharSet", "utf8mb4");

        migrationBuilder.CreateTable(name: "TrackShapePoints",
                                     columns: table => new
                                                       {
                                                           Id = table.Column<long>(type: "bigint", nullable: false)
                                                                     .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                                                           TrackShapeId = table.Column<long>(type: "bigint", nullable: false),
                                                           PointIndex = table.Column<int>(type: "int", nullable: false),
                                                           LapDistance = table.Column<float>(type: "float", nullable: false),
                                                           PositionX = table.Column<float>(type: "float", nullable: false),
                                                           PositionY = table.Column<float>(type: "float", nullable: false),
                                                           PositionZ = table.Column<float>(type: "float", nullable: false)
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
                                     comment: "TrackShapePoints table containing the points of a learned track outline in world coordinates.")
                        .Annotation("MySql:CharSet", "utf8mb4");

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