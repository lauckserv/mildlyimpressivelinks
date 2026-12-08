using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MildlyImpressive.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class PageSlugs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Pages are now served at /{slug} on one host; per-page hostnames are gone.
            migrationBuilder.DropTable(
                name: "PageDomains");

            migrationBuilder.AddColumn<string>(
                name: "Slug",
                table: "Pages",
                type: "character varying(40)",
                maxLength: 40,
                nullable: false,
                defaultValue: "");

            // Existing pages get an address from their name ("Riverside Choir" -> riverside-choir). Names that
            // are too short, reserved or already used get a suffix from the page id (riverside-choir-1a2b3c4d).
            // Owners can change it afterwards under Settings -> Address.
            migrationBuilder.Sql("""
                WITH base AS (
                    SELECT "Id", "CreatedAt",
                           trim(both '-' from left(regexp_replace(lower("Name"), '[^a-z0-9]+', '-', 'g'), 31)) AS b
                    FROM "Pages"
                ), ranked AS (
                    SELECT "Id", b, row_number() OVER (PARTITION BY b ORDER BY "CreatedAt", "Id") AS rn FROM base
                )
                UPDATE "Pages" p
                SET "Slug" = CASE
                    WHEN length(r.b) >= 2 AND r.rn = 1
                         AND r.b NOT LIKE 'signin-%' AND r.b NOT LIKE 'signout-%'
                         AND r.b NOT IN (
                            'admin', 'account', 'go', 'media', 'css', 'js', 'icons', 'healthz', 'error', 'not-found',
                            'about', 'accounts', 'api', 'app', 'assets', 'auth', 'blog', 'contact', 'dashboard', 'docs',
                            'edit', 'help', 'home', 'images', 'img', 'index', 'legal', 'link', 'links', 'login', 'logout',
                            'new', 'pages', 'privacy', 'register', 'security', 'settings', 'signin', 'signout', 'signup',
                            'static', 'status', 'support', 'terms', 'user', 'users', 'www')
                        THEN r.b
                    ELSE coalesce(nullif(r.b, ''), 'page') || '-' || right(replace(p."Id"::text, '-', ''), 8)
                END
                FROM ranked r
                WHERE r."Id" = p."Id";
                """);

            migrationBuilder.CreateIndex(
                name: "IX_Pages_Slug",
                table: "Pages",
                column: "Slug",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Pages_Slug",
                table: "Pages");

            migrationBuilder.DropColumn(
                name: "Slug",
                table: "Pages");

            migrationBuilder.CreateTable(
                name: "PageDomains",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PageId = table.Column<Guid>(type: "uuid", nullable: false),
                    Hostname = table.Column<string>(type: "character varying(253)", maxLength: 253, nullable: false),
                    IsPrimary = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PageDomains", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PageDomains_Pages_PageId",
                        column: x => x.PageId,
                        principalTable: "Pages",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PageDomains_Hostname",
                table: "PageDomains",
                column: "Hostname",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PageDomains_PageId",
                table: "PageDomains",
                column: "PageId");
        }
    }
}
