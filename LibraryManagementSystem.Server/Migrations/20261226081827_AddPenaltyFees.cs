using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LibraryManagementSystem.Server.Migrations
{
    /// <inheritdoc />
    public partial class AddPenaltyFees : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "ClosedForReimbursement",
                table: "Borrowings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "PenaltyFees",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: false),
                    BookId = table.Column<Guid>(type: "uuid", nullable: false),
                    BorrowingId = table.Column<Guid>(type: "uuid", nullable: true),
                    PenaltyAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    DateIssuedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ClearedById = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: true),
                    ClearedDateUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Remarks = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PenaltyFees", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PenaltyFees_AspNetUsers_ClearedById",
                        column: x => x.ClearedById,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PenaltyFees_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PenaltyFees_Books_BookId",
                        column: x => x.BookId,
                        principalTable: "Books",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PenaltyFees_Borrowings_BorrowingId",
                        column: x => x.BorrowingId,
                        principalTable: "Borrowings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PenaltyFees_BookId",
                table: "PenaltyFees",
                column: "BookId");

            migrationBuilder.CreateIndex(
                name: "IX_PenaltyFees_BorrowingId",
                table: "PenaltyFees",
                column: "BorrowingId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PenaltyFees_ClearedById",
                table: "PenaltyFees",
                column: "ClearedById");

            migrationBuilder.CreateIndex(
                name: "IX_PenaltyFees_UserId_Status",
                table: "PenaltyFees",
                columns: new[] { "UserId", "Status" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PenaltyFees");

            migrationBuilder.DropColumn(
                name: "ClosedForReimbursement",
                table: "Borrowings");
        }
    }
}
