using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class HardenRentalTransactions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_RentalCopies_BookCopyId",
                table: "RentalCopies");

            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                table: "RentalRequests",
                type: "rowversion",
                rowVersion: true,
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                table: "RentalCopies",
                type: "rowversion",
                rowVersion: true,
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                table: "BookCopies",
                type: "rowversion",
                rowVersion: true,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_RentalRequests_SubscriberId_BookId",
                table: "RentalRequests",
                columns: new[] { "SubscriberId", "BookId" },
                unique: true,
                filter: "[Status] = 1");

            migrationBuilder.CreateIndex(
                name: "IX_RentalCopies_BookCopyId",
                table: "RentalCopies",
                column: "BookCopyId",
                unique: true,
                filter: "[ReturnDate] IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_RentalRequests_SubscriberId_BookId",
                table: "RentalRequests");

            migrationBuilder.DropIndex(
                name: "IX_RentalCopies_BookCopyId",
                table: "RentalCopies");

            migrationBuilder.DropColumn(
                name: "RowVersion",
                table: "RentalRequests");

            migrationBuilder.DropColumn(
                name: "RowVersion",
                table: "RentalCopies");

            migrationBuilder.DropColumn(
                name: "RowVersion",
                table: "BookCopies");

            migrationBuilder.CreateIndex(
                name: "IX_RentalCopies_BookCopyId",
                table: "RentalCopies",
                column: "BookCopyId");
        }
    }
}
