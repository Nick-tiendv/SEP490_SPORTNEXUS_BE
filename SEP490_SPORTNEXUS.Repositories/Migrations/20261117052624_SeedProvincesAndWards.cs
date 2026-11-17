using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SEP490_SPORTNEXUS_BE.Repositories.Migrations
{
    /// <inheritdoc />
    public partial class SeedProvincesAndWards : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // =====================================================
            // 1. Tạo bảng Provinces + Wards trước
            // =====================================================
            migrationBuilder.CreateTable(
                name: "Provinces",
                columns: table => new
                {
                    Code = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Provinces", x => x.Code);
                });

            migrationBuilder.CreateTable(
                name: "Wards",
                columns: table => new
                {
                    Code = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    ProvinceCode = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Wards", x => x.Code);
                    table.ForeignKey(
                        name: "FK_Wards_Provinces_ProvinceCode",
                        column: x => x.ProvinceCode,
                        principalTable: "Provinces",
                        principalColumn: "Code",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Wards_ProvinceCode",
                table: "Wards",
                column: "ProvinceCode");

            // =====================================================
            // 2. Seed dữ liệu danh mục TRƯỚC
            // =====================================================
            migrationBuilder.InsertData(
                table: "Provinces",
                columns: new[] { "Code", "Name" },
                values: new object[,]
                {
                    { "01", "Thành phố Hà Nội" },
                    { "04", "Tỉnh Cao Bằng" },
                    { "08", "Tỉnh Tuyên Quang" },
                    { "11", "Tỉnh Điện Biên" },
                    { "12", "Tỉnh Lai Châu" },
                    { "14", "Tỉnh Sơn La" },
                    { "15", "Tỉnh Lào Cai" },
                    { "19", "Tỉnh Thái Nguyên" },
                    { "20", "Tỉnh Lạng Sơn" },
                    { "22", "Tỉnh Quảng Ninh" },
                    { "24", "Tỉnh Bắc Ninh" },
                    { "25", "Tỉnh Phú Thọ" },
                    { "31", "Thành phố Hải Phòng" },
                    { "33", "Tỉnh Hưng Yên" },
                    { "37", "Tỉnh Ninh Bình" },
                    { "38", "Tỉnh Thanh Hóa" },
                    { "40", "Tỉnh Nghệ An" },
                    { "42", "Tỉnh Hà Tĩnh" },
                    { "44", "Tỉnh Quảng Trị" },
                    { "46", "Thành phố Huế" },
                    { "48", "Thành phố Đà Nẵng" },
                    { "51", "Tỉnh Quảng Ngãi" },
                    { "52", "Tỉnh Gia Lai" },
                    { "56", "Tỉnh Khánh Hòa" },
                    { "66", "Tỉnh Đắk Lắk" },
                    { "68", "Tỉnh Lâm Đồng" },
                    { "75", "Tỉnh Đồng Nai" },
                    { "79", "Thành phố Hồ Chí Minh" },
                    { "80", "Tỉnh Tây Ninh" },
                    { "82", "Tỉnh Đồng Tháp" },
                    { "86", "Tỉnh Vĩnh Long" },
                    { "91", "Tỉnh An Giang" },
                    { "92", "Thành phố Cần Thơ" },
                    { "96", "Tỉnh Cà Mau" }
                });

            migrationBuilder.InsertData(
                table: "Wards",
                columns: new[] { "Code", "ProvinceCode", "Name" },
                values: new object[,]
                {
                    // Hà Nội (01)
                    { "00004", "01", "Phường Ba Đình" },
                    { "00008", "01", "Phường Ngọc Hà" },
                    { "00025", "01", "Phường Giảng Võ" },
                    { "00070", "01", "Phường Hoàn Kiếm" },
                    { "00082", "01", "Phường Cửa Nam" },
                    { "00091", "01", "Phường Phú Thượng" },
                    { "00103", "01", "Phường Tây Hồ" },
                    { "00118", "01", "Phường Bồ Đề" },

                    // TP. Hồ Chí Minh (79)
                    { "26734", "79", "Phường Bến Nghé" },
                    { "26737", "79", "Phường Đa Kao" },
                    { "26740", "79", "Phường Bến Thành" },
                    { "26743", "79", "Phường Nguyễn Thái Bình" },
                    { "26746", "79", "Phường Phạm Ngũ Lão" },
                    { "26749", "79", "Phường Cầu Ông Lãnh" },
                    { "26752", "79", "Phường Cô Giang" },
                    { "26755", "79", "Phường Nguyễn Cư Trinh" },
                    { "26758", "79", "Phường Cầu Kho" },

                    // Đà Nẵng (48)
                    { "20227", "48", "Phường Hải Châu" },
                    { "20230", "48", "Phường Thanh Bình" },
                    { "20233", "48", "Phường Thuận Phước" },
                    { "20236", "48", "Phường Thạch Thang" },
                    { "20239", "48", "Phường Hải Châu I" },
                    { "20242", "48", "Phường Phước Ninh" },

                    // Hải Phòng (31)
                    { "11311", "31", "Phường Hồng Bàng" },
                    { "11314", "31", "Phường Hạ Lý" },
                    { "11317", "31", "Phường Sở Dầu" },
                    { "11320", "31", "Phường Trại Chuối" },

                    // Cần Thơ (92)
                    { "31117", "92", "Phường Ninh Kiều" },
                    { "31120", "92", "Phường Cái Khế" },
                    { "31123", "92", "Phường An Hòa" },
                    { "31126", "92", "Phường Thới Bình" }
                });

            // =====================================================
            // 3. Thêm cột mới vào Facilities (NULLABLE trước)
            // =====================================================
            migrationBuilder.AddColumn<string>(
                name: "ProvinceCode",
                table: "Facilities",
                type: "character varying(10)",
                maxLength: 10,
                nullable: true);           // ← quan trọng: nullable

            migrationBuilder.AddColumn<string>(
                name: "WardCode",
                table: "Facilities",
                type: "character varying(10)",
                maxLength: 10,
                nullable: true);           // ← quan trọng: nullable

            migrationBuilder.AddColumn<string>(
                name: "StreetAddress",
                table: "Facilities",
                type: "character varying(250)",
                maxLength: 250,
                nullable: true);

            // =====================================================
            // 4. (Tùy chọn) Chuyển dữ liệu cũ → mã mới
            // =====================================================
            // Ví dụ map đơn giản theo tên (chỉ chạy được nếu dữ liệu cũ khớp)
            migrationBuilder.Sql(@"
    -- Map Province theo từng trường hợp cụ thể
    UPDATE ""Facilities"" SET ""ProvinceCode"" = '01' WHERE ""Province"" ILIKE '%Hà Nội%' OR ""Province"" ILIKE '%Ha Noi%';
    UPDATE ""Facilities"" SET ""ProvinceCode"" = '79' WHERE ""Province"" ILIKE '%Hồ Chí Minh%' OR ""Province"" ILIKE '%Sài Gòn%' OR ""Province"" ILIKE '%TP.HCM%' OR ""Province"" ILIKE '%HCM%';
    UPDATE ""Facilities"" SET ""ProvinceCode"" = '48' WHERE ""Province"" ILIKE '%Đà Nẵng%' OR ""Province"" ILIKE '%Da Nang%';
    UPDATE ""Facilities"" SET ""ProvinceCode"" = '31' WHERE ""Province"" ILIKE '%Hải Phòng%' OR ""Province"" ILIKE '%Hai Phong%';
    UPDATE ""Facilities"" SET ""ProvinceCode"" = '92' WHERE ""Province"" ILIKE '%Cần Thơ%' OR ""Province"" ILIKE '%Can Tho%';

    -- Map một số District phổ biến (ví dụ)
    UPDATE ""Facilities"" f
    SET ""WardCode"" = '00004'   -- Phường Ba Đình
    WHERE f.""ProvinceCode"" = '01' AND f.""District"" ILIKE '%Ba Đình%';

    UPDATE ""Facilities"" f
    SET ""WardCode"" = '26734'   -- Phường Bến Nghé
    WHERE f.""ProvinceCode"" = '79' AND (f.""District"" ILIKE '%Quận 1%' OR f.""District"" ILIKE '%Q.1%');

    -- Các dòng còn lại gán mặc định (phường mặc định phải thuộc đúng tỉnh đã map)
    UPDATE ""Facilities"" SET ""ProvinceCode"" = '01' WHERE ""ProvinceCode"" IS NULL;

    UPDATE ""Facilities"" f
    SET ""WardCode"" = (SELECT MIN(w.""Code"") FROM ""Wards"" w WHERE w.""ProvinceCode"" = f.""ProvinceCode"")
    WHERE f.""WardCode"" IS NULL;

    UPDATE ""Facilities""
    SET ""StreetAddress"" = COALESCE(""StreetAddress"", LEFT(""Address"", 250), 'Chưa cập nhật')
    WHERE ""StreetAddress"" IS NULL;
");

            // Nếu không chắc dữ liệu cũ, có thể gán tạm 1 mã hợp lệ:
            // migrationBuilder.Sql(@"UPDATE ""Facilities"" SET ""ProvinceCode"" = '01', ""WardCode"" = '00004' WHERE ""ProvinceCode"" IS NULL;");

            // =====================================================
            // 5. Đặt NOT NULL + tạo Index + FK
            // =====================================================
            migrationBuilder.AlterColumn<string>(
                name: "ProvinceCode",
                table: "Facilities",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(10)",
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "WardCode",
                table: "Facilities",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(10)",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Facilities_ProvinceCode",
                table: "Facilities",
                column: "ProvinceCode");

            migrationBuilder.CreateIndex(
                name: "IX_Facilities_WardCode",
                table: "Facilities",
                column: "WardCode");

            migrationBuilder.AddForeignKey(
                name: "FK_Facilities_Provinces_ProvinceCode",
                table: "Facilities",
                column: "ProvinceCode",
                principalTable: "Provinces",
                principalColumn: "Code",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Facilities_Wards_WardCode",
                table: "Facilities",
                column: "WardCode",
                principalTable: "Wards",
                principalColumn: "Code",
                onDelete: ReferentialAction.Restrict);

            // =====================================================
            // 6. Xóa cột cũ
            // =====================================================
            migrationBuilder.DropColumn(name: "Address", table: "Facilities");
            migrationBuilder.DropColumn(name: "Province", table: "Facilities");
            migrationBuilder.DropColumn(name: "District", table: "Facilities");

            // (Phần Drop/Add FK OwnerId bạn có thể giữ hoặc bỏ nếu không cần thay đổi)
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Facilities_Accounts_OwnerId",
                table: "Facilities");

            migrationBuilder.DropForeignKey(
                name: "FK_Facilities_Provinces_ProvinceCode",
                table: "Facilities");

            migrationBuilder.DropForeignKey(
                name: "FK_Facilities_Wards_WardCode",
                table: "Facilities");

            migrationBuilder.DropTable(
                name: "Wards");

            migrationBuilder.DropTable(
                name: "Provinces");

            migrationBuilder.DropIndex(
                name: "IX_Facilities_ProvinceCode",
                table: "Facilities");

            migrationBuilder.DropIndex(
                name: "IX_Facilities_WardCode",
                table: "Facilities");

            migrationBuilder.DropColumn(
                name: "ProvinceCode",
                table: "Facilities");

            migrationBuilder.DropColumn(
                name: "StreetAddress",
                table: "Facilities");

            migrationBuilder.DropColumn(
                name: "WardCode",
                table: "Facilities");

            migrationBuilder.AddColumn<string>(
                name: "Address",
                table: "Facilities",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "District",
                table: "Facilities",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Province",
                table: "Facilities",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Facilities_Accounts_OwnerId",
                table: "Facilities",
                column: "OwnerId",
                principalTable: "Accounts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
