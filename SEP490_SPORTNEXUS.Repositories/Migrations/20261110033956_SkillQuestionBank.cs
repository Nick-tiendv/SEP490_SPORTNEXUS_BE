using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SEP490_SPORTNEXUS_BE.Repositories.Migrations
{
    /// <inheritdoc />
    public partial class SkillQuestionBank : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "FormVersion",
                table: "SkillAssessments",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "SkillQuestions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Text = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    Type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ScoringRule = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    MaxPoints = table.Column<int>(type: "integer", nullable: false),
                    OrderIndex = table.Column<int>(type: "integer", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SkillQuestions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SkillQuestionOptions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    QuestionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Value = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Label = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Points = table.Column<int>(type: "integer", nullable: false),
                    OrderIndex = table.Column<int>(type: "integer", nullable: false),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SkillQuestionOptions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SkillQuestionOptions_SkillQuestions_QuestionId",
                        column: x => x.QuestionId,
                        principalTable: "SkillQuestions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SkillQuestionOptions_QuestionId",
                table: "SkillQuestionOptions",
                column: "QuestionId");

            migrationBuilder.CreateIndex(
                name: "IX_SkillQuestions_ScoringRule_Code",
                table: "SkillQuestions",
                columns: new[] { "ScoringRule", "Code" });

            // Bộ câu hỏi mặc định (giống SkillAssessmentRules): 9 câu chung + 5 câu kỹ thuật cho mỗi luật môn và GENERIC
            migrationBuilder.Sql(@"INSERT INTO ""SkillQuestions"" (""Id"", ""Code"", ""Text"", ""Type"", ""ScoringRule"", ""MaxPoints"", ""OrderIndex"", ""IsActive"", ""CreatedAt"", ""UpdatedAt"", ""IsDeleted"") VALUES
('688ada25-e434-55b8-a259-7d5a4608889f', 'YEARS', 'Bạn đã chơi môn này bao lâu?', 'SINGLE_CHOICE', NULL, 0, 1, true, NOW(), NULL, false),
('ddcd99bc-d84e-5663-8d3f-492536b60914', 'FREQUENCY', 'Hiện tại mỗi tuần bạn chơi mấy buổi?', 'SINGLE_CHOICE', NULL, 0, 2, true, NOW(), NULL, false),
('e4701ba2-aeeb-5979-9ff6-2504e9346210', 'SESSION', 'Mỗi buổi bạn thường chơi bao lâu?', 'SINGLE_CHOICE', NULL, 0, 3, true, NOW(), NULL, false),
('a7b0dc5a-d231-5a8e-8201-a0c622d05382', 'CONTEXT', 'Bạn thường chơi trong môi trường nào?', 'SINGLE_CHOICE', NULL, 0, 4, true, NOW(), NULL, false),
('a8b2f047-eb01-5147-957d-d907e7664c70', 'COACHING', 'Bạn đã từng học bài bản với huấn luyện viên chưa?', 'SINGLE_CHOICE', NULL, 0, 5, true, NOW(), NULL, false),
('aeec36d4-35f0-5699-981c-fb7b9ea469e2', 'TOURNAMENT_LEVEL', 'Cấp giải cao nhất bạn đã thi đấu?', 'SINGLE_CHOICE', NULL, 0, 6, true, NOW(), NULL, false),
('966704f6-d9ad-530b-a3a1-a3539a6815a8', 'BEST_RESULT', 'Thành tích tốt nhất của bạn ở cấp giải đó?', 'SINGLE_CHOICE', NULL, 0, 7, true, NOW(), NULL, false),
('49d15bb3-af98-5d1d-a5a6-222451a5a5a2', 'RECENT_TOURNAMENTS', '12 tháng qua bạn đánh bao nhiêu giải?', 'SINGLE_CHOICE', NULL, 0, 8, true, NOW(), NULL, false),
('4a997f2e-5a4e-5285-83bb-2b2f04eb22fd', 'SELF_LEVEL', 'Bạn tự đánh giá trình độ của mình?', 'SINGLE_CHOICE', NULL, 0, 9, true, NOW(), NULL, false),
('90cd5a7a-a0f6-5e8f-8017-31bcaa463e02', 'TECH_1', 'Giao cầu', 'SCALE_1_5', 'BADMINTON', 5, 1, true, NOW(), NULL, false),
('42a5d18f-a7a3-5a18-85af-ca05cdc99bba', 'TECH_2', 'Đập cầu (smash)', 'SCALE_1_5', 'BADMINTON', 5, 2, true, NOW(), NULL, false),
('03b5a0cc-025a-545d-92f4-c71052280c7d', 'TECH_3', 'Bỏ nhỏ / đánh lưới', 'SCALE_1_5', 'BADMINTON', 5, 3, true, NOW(), NULL, false),
('635eb190-d59e-543e-b47d-f9277562b929', 'TECH_4', 'Di chuyển bộ chân', 'SCALE_1_5', 'BADMINTON', 5, 4, true, NOW(), NULL, false),
('d0d2bde7-8e79-5e34-8a33-fb165ff484a1', 'TECH_5', 'Phối hợp đánh đôi', 'SCALE_1_5', 'BADMINTON', 5, 5, true, NOW(), NULL, false),
('0a82bada-7a47-5ee2-9d9b-4d2e12f25c70', 'TECH_1', 'Giao bóng', 'SCALE_1_5', 'TENNIS', 5, 1, true, NOW(), NULL, false),
('68f67c15-6e17-5854-a1d6-a35dbb44508c', 'TECH_2', 'Thuận tay (forehand)', 'SCALE_1_5', 'TENNIS', 5, 2, true, NOW(), NULL, false),
('0295fd62-114c-5762-90b8-256696602754', 'TECH_3', 'Trái tay (backhand)', 'SCALE_1_5', 'TENNIS', 5, 3, true, NOW(), NULL, false),
('e69a25c5-005b-505a-9f02-8fd049289d14', 'TECH_4', 'Vô-lê lên lưới', 'SCALE_1_5', 'TENNIS', 5, 4, true, NOW(), NULL, false),
('0c71436d-6a06-5a43-86e1-a7a539264712', 'TECH_5', 'Di chuyển và chọn vị trí', 'SCALE_1_5', 'TENNIS', 5, 5, true, NOW(), NULL, false),
('ca45f7f8-f1bf-5f25-85a9-d4c19258a3c4', 'TECH_1', 'Giao bóng và trả giao', 'SCALE_1_5', 'PICKLEBALL', 5, 1, true, NOW(), NULL, false),
('31ec9be3-a1ab-55f5-b66a-6cdf941383f8', 'TECH_2', 'Dink (bỏ nhỏ khu bếp)', 'SCALE_1_5', 'PICKLEBALL', 5, 2, true, NOW(), NULL, false),
('9cb02b88-cd89-5014-848e-9548abbc7e95', 'TECH_3', 'Third shot drop', 'SCALE_1_5', 'PICKLEBALL', 5, 3, true, NOW(), NULL, false),
('c1fc5159-49e6-5f59-af41-80afb7e6a5c3', 'TECH_4', 'Vô-lê', 'SCALE_1_5', 'PICKLEBALL', 5, 4, true, NOW(), NULL, false),
('c24f273c-adfe-5c49-87b2-039eab543e28', 'TECH_5', 'Phối hợp đánh đôi', 'SCALE_1_5', 'PICKLEBALL', 5, 5, true, NOW(), NULL, false),
('bf4354ec-1e33-574b-90d2-cd9d2b23e15c', 'TECH_1', 'Giao bóng xoáy', 'SCALE_1_5', 'TABLE_TENNIS', 5, 1, true, NOW(), NULL, false),
('8d601465-094d-578f-833c-6c51e30eb2c1', 'TECH_2', 'Giật bóng (topspin)', 'SCALE_1_5', 'TABLE_TENNIS', 5, 2, true, NOW(), NULL, false),
('d34c2ef7-a77e-5be9-9cc0-0eb74e4d6500', 'TECH_3', 'Chặn / gò bóng', 'SCALE_1_5', 'TABLE_TENNIS', 5, 3, true, NOW(), NULL, false),
('13983643-29a0-557e-b9b6-07927fa8dcff', 'TECH_4', 'Đỡ giao bóng', 'SCALE_1_5', 'TABLE_TENNIS', 5, 4, true, NOW(), NULL, false),
('8f8471d5-643c-5d89-a167-6df9035d7d97', 'TECH_5', 'Di chuyển', 'SCALE_1_5', 'TABLE_TENNIS', 5, 5, true, NOW(), NULL, false),
('ccad8d2b-f17f-52dd-a847-f6e29ecd4a11', 'TECH_1', 'Phát bóng', 'SCALE_1_5', 'VOLLEYBALL', 5, 1, true, NOW(), NULL, false),
('29ff8c34-a0c9-5e93-9385-f33cc1bf80e8', 'TECH_2', 'Đệm bóng', 'SCALE_1_5', 'VOLLEYBALL', 5, 2, true, NOW(), NULL, false),
('02d30d97-3fae-5552-8111-304974019d37', 'TECH_3', 'Chuyền bóng', 'SCALE_1_5', 'VOLLEYBALL', 5, 3, true, NOW(), NULL, false),
('ff158935-6274-5e08-8c80-ceb776649e38', 'TECH_4', 'Đập bóng', 'SCALE_1_5', 'VOLLEYBALL', 5, 4, true, NOW(), NULL, false),
('eaca05c7-d526-5060-b7e5-9654d516799b', 'TECH_5', 'Chắn bóng', 'SCALE_1_5', 'VOLLEYBALL', 5, 5, true, NOW(), NULL, false),
('9b47a81a-4538-5d04-b666-166e089115e0', 'TECH_1', 'Kiểm soát bóng', 'SCALE_1_5', 'FOOTBALL', 5, 1, true, NOW(), NULL, false),
('9c57d6ff-2b03-5676-a130-b5f003169d0e', 'TECH_2', 'Chuyền bóng', 'SCALE_1_5', 'FOOTBALL', 5, 2, true, NOW(), NULL, false),
('85a82b75-6bfc-5bb7-8d30-033c548fac7d', 'TECH_3', 'Dứt điểm', 'SCALE_1_5', 'FOOTBALL', 5, 3, true, NOW(), NULL, false),
('68268e8f-2bd1-51d3-b05b-f111a8becb7a', 'TECH_4', 'Phòng ngự / tranh chấp', 'SCALE_1_5', 'FOOTBALL', 5, 4, true, NOW(), NULL, false),
('52006455-bbbf-5b10-b85e-745ddfbe8714', 'TECH_5', 'Thể lực và chọn vị trí', 'SCALE_1_5', 'FOOTBALL', 5, 5, true, NOW(), NULL, false),
('2ae9635b-2e04-5530-8c8f-a4bf5998f909', 'TECH_1', 'Dẫn bóng', 'SCALE_1_5', 'BASKETBALL', 5, 1, true, NOW(), NULL, false),
('582e8f29-fea4-5358-a4f2-ac0a22f44cbc', 'TECH_2', 'Ném rổ', 'SCALE_1_5', 'BASKETBALL', 5, 2, true, NOW(), NULL, false),
('d129c850-a2f2-5435-aef1-ee8c27548521', 'TECH_3', 'Chuyền bóng', 'SCALE_1_5', 'BASKETBALL', 5, 3, true, NOW(), NULL, false),
('50199ad1-9ae2-52c5-912e-d9de9dedd933', 'TECH_4', 'Phòng ngự', 'SCALE_1_5', 'BASKETBALL', 5, 4, true, NOW(), NULL, false),
('01966528-bb8c-5910-b3c3-05f188cdbb4f', 'TECH_5', 'Tranh bóng bật bảng', 'SCALE_1_5', 'BASKETBALL', 5, 5, true, NOW(), NULL, false),
('d7177c88-f62a-595c-bc27-086e775d0b6b', 'TECH_1', 'Kỹ thuật cơ bản', 'SCALE_1_5', 'GENERIC', 5, 1, true, NOW(), NULL, false),
('7678091b-1a55-511b-b888-09b1afdf632b', 'TECH_2', 'Kỹ thuật nâng cao', 'SCALE_1_5', 'GENERIC', 5, 2, true, NOW(), NULL, false),
('e7113955-5e30-54e3-9a51-0f5fca60c736', 'TECH_3', 'Chiến thuật', 'SCALE_1_5', 'GENERIC', 5, 3, true, NOW(), NULL, false),
('5f172187-cd8f-54de-b438-8ec5af5b763f', 'TECH_4', 'Thể lực', 'SCALE_1_5', 'GENERIC', 5, 4, true, NOW(), NULL, false),
('c6285633-c629-5465-9583-5eb2c7c97248', 'TECH_5', 'Thi đấu đồng đội', 'SCALE_1_5', 'GENERIC', 5, 5, true, NOW(), NULL, false);");
            migrationBuilder.Sql(@"INSERT INTO ""SkillQuestionOptions"" (""Id"", ""QuestionId"", ""Value"", ""Label"", ""Points"", ""OrderIndex"", ""IsDeleted"") VALUES
('9364bd85-3d40-5ef4-b453-cb021855c0f9', '688ada25-e434-55b8-a259-7d5a4608889f', 'UNDER_6M', 'Dưới 6 tháng', 0, 0, false),
('1e4e14ac-9def-5e22-807d-da23ce94a66d', '688ada25-e434-55b8-a259-7d5a4608889f', '6M_1Y', '6 tháng - 1 năm', 3, 1, false),
('f1a734e1-5d97-54c4-a33b-dc3700fbadf7', '688ada25-e434-55b8-a259-7d5a4608889f', '1_3Y', '1 - 3 năm', 7, 2, false),
('cfce66b7-2b2f-50d6-846d-c41e02a2697e', '688ada25-e434-55b8-a259-7d5a4608889f', '3_5Y', '3 - 5 năm', 11, 3, false),
('4b50bd7f-7b25-5ad9-acdf-71d5f93d4698', '688ada25-e434-55b8-a259-7d5a4608889f', 'OVER_5Y', 'Trên 5 năm', 15, 4, false),
('6dfda816-b9fe-5250-bfbc-8fa71dd4f1fa', 'ddcd99bc-d84e-5663-8d3f-492536b60914', 'RARELY', 'Dưới 1 buổi', 0, 0, false),
('0b757826-d8fa-557f-85ab-2e15b53b048d', 'ddcd99bc-d84e-5663-8d3f-492536b60914', 'ONE', '1 buổi', 3, 1, false),
('452e5bc9-34ec-5fbd-81bb-2cb77aeae0e1', 'ddcd99bc-d84e-5663-8d3f-492536b60914', 'TWO_THREE', '2 - 3 buổi', 6, 2, false),
('68b31b0d-abe7-597c-9bee-8331177b8679', 'ddcd99bc-d84e-5663-8d3f-492536b60914', 'FOUR_PLUS', 'Từ 4 buổi', 8, 3, false),
('c859d746-acdc-52be-85f9-465e3a4ad3c3', 'e4701ba2-aeeb-5979-9ff6-2504e9346210', 'UNDER_1H', 'Dưới 1 giờ', 0, 0, false),
('26ba7609-55db-5118-a7a1-c643921c69eb', 'e4701ba2-aeeb-5979-9ff6-2504e9346210', '1_2H', '1 - 2 giờ', 2, 1, false),
('b5eafa57-6a00-5653-87d8-e7e9b003c89d', 'e4701ba2-aeeb-5979-9ff6-2504e9346210', 'OVER_2H', 'Trên 2 giờ', 3, 2, false),
('265aae30-52c1-5c8e-b6b7-f5cfe7595b7e', 'a7b0dc5a-d231-5a8e-8201-a0c622d05382', 'FRIENDS', 'Chơi vui với bạn bè', 0, 0, false),
('26579d36-f1ca-56e3-b4c2-5a7a93304a7d', 'a7b0dc5a-d231-5a8e-8201-a0c622d05382', 'CLUB', 'Câu lạc bộ / nhóm chơi thường xuyên', 3, 1, false),
('1bef60f9-8e5b-594c-9333-33035ace6404', 'a7b0dc5a-d231-5a8e-8201-a0c622d05382', 'TEAM_TRAINING', 'Đội tuyển / tập luyện có giáo án', 5, 2, false),
('a39815cf-3534-571d-aa38-d257c1fa2dae', 'a8b2f047-eb01-5147-957d-d907e7664c70', 'NONE', 'Chưa từng', 0, 0, false),
('a81bdc51-66fa-59f4-9bb1-cdbe0920c142', 'a8b2f047-eb01-5147-957d-d907e7664c70', 'SHORT', 'Có, dưới 6 tháng', 2, 1, false),
('d21c78da-5228-5407-86ac-f255ffde5188', 'a8b2f047-eb01-5147-957d-d907e7664c70', 'LONG', 'Có, từ 6 tháng trở lên', 4, 2, false),
('288c295e-33ca-563b-bc55-eb6bec34fdf8', 'aeec36d4-35f0-5699-981c-fb7b9ea469e2', 'NONE', 'Chưa từng đánh giải', 0, 0, false),
('9cf5eae6-27e8-521b-9e9c-607d2960eaae', 'aeec36d4-35f0-5699-981c-fb7b9ea469e2', 'LOCAL', 'Giải phong trào / ao làng', 5, 1, false),
('0732e2c6-f7cf-5be2-a8b4-d27b1d9d83fd', 'aeec36d4-35f0-5699-981c-fb7b9ea469e2', 'DISTRICT', 'Cấp quận / huyện, giải mở rộng', 10, 2, false),
('99ee624d-144a-53eb-8964-d21db12b09c5', 'aeec36d4-35f0-5699-981c-fb7b9ea469e2', 'PROVINCE', 'Cấp tỉnh / thành phố', 15, 3, false),
('e71d6903-d0a0-5a4c-b228-2b2db662cb1e', 'aeec36d4-35f0-5699-981c-fb7b9ea469e2', 'NATIONAL', 'Cấp quốc gia trở lên', 20, 4, false),
('09c076f5-9d50-57c6-9504-ea553442eed9', '966704f6-d9ad-530b-a3a1-a3539a6815a8', 'NONE', 'Chưa đánh giải', 0, 0, false),
('585f825a-25d8-5a24-b45c-02c991faabdf', '966704f6-d9ad-530b-a3a1-a3539a6815a8', 'PARTICIPATED', 'Tham gia', 1, 1, false),
('2a0526b7-ea4f-538a-a8d4-45caed059655', '966704f6-d9ad-530b-a3a1-a3539a6815a8', 'TOP8', 'Vào tứ kết / top 8', 2, 2, false),
('ae8420b0-c844-547c-ac77-f0cd99b5c789', '966704f6-d9ad-530b-a3a1-a3539a6815a8', 'TOP4', 'Vào bán kết / top 4', 3, 3, false),
('2fcb6d68-40be-52d7-805d-c958736dd5dc', '966704f6-d9ad-530b-a3a1-a3539a6815a8', 'RUNNER_UP', 'Á quân', 4, 4, false),
('a64e73e1-a2f1-53c7-96eb-c14cccb65205', '966704f6-d9ad-530b-a3a1-a3539a6815a8', 'CHAMPION', 'Vô địch', 5, 5, false),
('b2ca03a6-c27b-5168-b7eb-21cb6a60360f', '49d15bb3-af98-5d1d-a5a6-222451a5a5a2', 'ZERO', 'Không giải nào', 0, 0, false),
('78c29ead-27ab-5df4-949d-0b1ed6107b08', '49d15bb3-af98-5d1d-a5a6-222451a5a5a2', 'ONE_TWO', '1 - 2 giải', 2, 1, false),
('30e8b0af-cbcc-5269-af05-3b1b3f53fc12', '49d15bb3-af98-5d1d-a5a6-222451a5a5a2', 'THREE_FIVE', '3 - 5 giải', 3, 2, false),
('39c61ac3-58c2-5d77-8736-ffedc1fe41ce', '49d15bb3-af98-5d1d-a5a6-222451a5a5a2', 'SIX_PLUS', 'Từ 6 giải', 5, 3, false),
('39980238-1a01-5392-81a3-8cd67f3ca281', '4a997f2e-5a4e-5285-83bb-2b2f04eb22fd', 'BEGINNER', 'Mới chơi', 0, 0, false),
('466be989-1307-543a-833a-83aa92d60320', '4a997f2e-5a4e-5285-83bb-2b2f04eb22fd', 'INTERMEDIATE', 'Trung bình', 3, 1, false),
('7c256bc7-a5ba-5980-9235-88a8fae9dcb0', '4a997f2e-5a4e-5285-83bb-2b2f04eb22fd', 'ADVANCED', 'Khá', 6, 2, false),
('d23fd71f-0896-54a7-9623-673b2cb4fb82', '4a997f2e-5a4e-5285-83bb-2b2f04eb22fd', 'PROFESSIONAL', 'Giỏi / bán chuyên trở lên', 10, 3, false);");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SkillQuestionOptions");

            migrationBuilder.DropTable(
                name: "SkillQuestions");

            migrationBuilder.DropColumn(
                name: "FormVersion",
                table: "SkillAssessments");
        }
    }
}
