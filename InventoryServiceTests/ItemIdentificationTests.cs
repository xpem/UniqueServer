using Anthropic;
using ClaudeService;
using InventoryModels.DTOs;
using InventoryRepos.Interfaces;
using InventoryServices.Service;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using InventoryModels.Req;
using SkiaSharp;
using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Text;
using System.Text.Json;

namespace InventoryBLLTests
{
    /// <summary>Nenhum teste aqui chama a API de verdade.</summary>
    [TestClass]
    public class ItemIdentificationTests
    {
        private static readonly List<Category> Categories =
        [
            new()
            {
                Id = 3, Name = "Games", Color = "#000000", CreatedAt = DateTime.UtcNow,
                SubCategories = [new() { Id = 12, Name = "Consoles", CategoryId = 3, CreatedAt = DateTime.UtcNow }],
            },
            new()
            {
                Id = 4, Name = "Informática", Color = "#000000", CreatedAt = DateTime.UtcNow,
                SubCategories = [new() { Id = 20, Name = "Notebooks", CategoryId = 4, CreatedAt = DateTime.UtcNow }],
            },
        ];

        private string _folder = null!;
        private readonly Mock<IItemRepo> _itemRepo = new();
        private readonly List<ItemIdentification> _records = [];

        /// <summary>Repositório em memória: o teste olha o que ficou gravado em _records.</summary>
        private IItemIdentificationRepo Records()
        {
            Mock<IItemIdentificationRepo> repo = new();
            repo.Setup(r => r.CreateAsync(It.IsAny<ItemIdentification>()))
                .Callback<ItemIdentification>(record => { record.Id = _records.Count + 1; _records.Add(record); });
            repo.Setup(r => r.GetByIdAsync(It.IsAny<int>(), It.IsAny<int>()))
                .ReturnsAsync((int uid, int id) => _records.Find(r => r.UserId == uid && r.Id == id));
            repo.Setup(r => r.CountSinceAsync(It.IsAny<int>(), It.IsAny<DateTime>()))
                .ReturnsAsync((int uid, DateTime since) => _records.Count(r => r.UserId == uid && r.CreatedAt >= since));
            return repo.Object;
        }

        [TestInitialize]
        public void CreateFolder() => _folder = Path.Combine(Path.GetTempPath(), "identificacao-" + Guid.NewGuid().ToString("N"));

        [TestCleanup]
        public void DeleteFolder()
        {
            if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
        }

        private static byte[] Jpeg(int width, int height)
        {
            using SKBitmap bitmap = new(width, height);
            bitmap.Erase(SKColors.SteelBlue);
            using SKData data = bitmap.Encode(SKEncodedImageFormat.Jpeg, 90);
            return data.ToArray();
        }

        private static (int Width, int Height) SizeOf(byte[] image)
        {
            using SKBitmap bitmap = SKBitmap.Decode(image);
            return (bitmap.Width, bitmap.Height);
        }

        private async Task<ItemIdentificationResult> IdentifyAsync(string json, bool completed = true, byte[]? photo = null)
        {
            Mock<ICategoryRepo> categoryRepo = new();
            categoryRepo.Setup(r => r.GetByIdWithSubCategoriesAsync(1, null)).ReturnsAsync(Categories);

            Mock<IClaudeVisionClient> claude = new();
            claude.Setup(c => c.AskAboutImageAsync(It.IsAny<ClaudeVisionRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new ClaudeVisionResult(json, completed, completed ? "end_turn" : "max_tokens",
                    "claude-haiku-5-5", 100, 50, TimeSpan.Zero));

            return await new ItemIdentificationService(categoryRepo.Object, claude.Object, new IdentificationPhotoStore(_folder), Records(), _itemRepo.Object)
                .IdentifyAsync(1, photo ?? Jpeg(40, 30));
        }

        private static string Answer(int? categoryId, int? subCategoryId, string name = "Valve Steam Deck")
            => JsonSerializer.Serialize(new
            {
                name,
                technicalDescription = "Console portátil",
                categoryId,
                subCategoryId,
                confidence = "alta",
                doubts = new[] { "LCD ou OLED" },
            });

        [TestMethod]
        public async Task Identify_Returns_The_Suggested_Item()
        {
            ItemIdentificationResult result = await IdentifyAsync(Answer(3, 12));

            Assert.AreEqual("Valve Steam Deck", result.Item!.Name);
            Assert.AreEqual(3, result.Item.CategoryId);
            Assert.AreEqual(12, result.Item.SubCategoryId);
            Assert.AreEqual("LCD ou OLED", result.Item.Doubts.Single());
        }

        [TestMethod]
        [DataRow(99, 12, null, null)] // categoria que não existe
        [DataRow(3, 20, 3, null)]     // subcategoria de outra categoria
        public async Task Identify_Drops_Ids_That_Do_Not_Match_The_User_Categories(int categoryId, int subCategoryId, int? expectedCategory, int? expectedSubCategory)
        {
            ItemIdentificationResult result = await IdentifyAsync(Answer(categoryId, subCategoryId));

            Assert.AreEqual(expectedCategory, result.Item!.CategoryId);
            Assert.AreEqual(expectedSubCategory, result.Item.SubCategoryId);
        }

        [TestMethod]
        public async Task Identify_Truncates_A_Name_Longer_Than_The_Column()
        {
            ItemIdentificationResult result = await IdentifyAsync(Answer(null, null, new string('a', 300)));

            Assert.AreEqual(249, result.Item!.Name.Length);
        }

        [TestMethod]
        [DataRow("{\"name\":\"Valve", false)] // resposta cortada
        [DataRow("não é json", true)]
        public async Task Identify_Returns_No_Item_For_An_Unusable_Answer(string json, bool completed)
        {
            ItemIdentificationResult result = await IdentifyAsync(json, completed);

            Assert.IsNull(result.Item);
            Assert.AreEqual(100, result.Response!.InputTokens);
        }

        [TestMethod]
        public async Task VisionClient_Sends_Image_Schema_And_Model_And_Reads_The_Response()
        {
            FakeApi api = new();
            using HttpClient http = new(api);
            AnthropicClient anthropic = new() { ApiKey = "chave-de-teste", HttpClient = http, MaxRetries = 0 };
            ClaudeVisionClient client = new(anthropic, new ClaudeOptions { ApiKey = "chave-de-teste" });

            Dictionary<string, JsonElement> schema = new() { ["type"] = JsonSerializer.SerializeToElement("object") };

            ClaudeVisionResult result = await client.AskAboutImageAsync(
                new ClaudeVisionRequest("sistema", "pergunta", [1, 2, 3], "image/jpeg", schema));

            JsonElement sent = JsonDocument.Parse(api.RequestBody!).RootElement;
            JsonElement image = sent.GetProperty("messages")[0].GetProperty("content")[0].GetProperty("source");
            JsonElement output = sent.GetProperty("output_config");

            Assert.AreEqual("claude-haiku-5-5", sent.GetProperty("model").GetString());
            Assert.AreEqual("low", output.GetProperty("effort").GetString());
            Assert.AreEqual("json_schema", output.GetProperty("format").GetProperty("type").GetString());
            Assert.AreEqual("image/jpeg", image.GetProperty("media_type").GetString());
            Assert.AreEqual(Convert.ToBase64String([1, 2, 3]), image.GetProperty("data").GetString());

            Assert.AreEqual("{\"ok\":true}", result.Json);
            Assert.IsTrue(result.Completed);
            Assert.AreEqual(11, result.InputTokens);
            Assert.AreEqual(7, result.OutputTokens);
        }

        [TestMethod]
        public async Task Identify_Saves_The_Reduced_Photo()
        {
            ItemIdentificationResult result = await IdentifyAsync(Answer(3, 12), photo: Jpeg(3000, 1000));

            string saved = Directory.GetFiles(_folder).Single(); // não sobra arquivo .tmp
            Assert.AreEqual(result.PhotoName, Path.GetFileName(saved));
            Assert.AreEqual((IdentificationPhoto.MaxSide, 523), SizeOf(File.ReadAllBytes(saved)));
        }

        [TestMethod]
        public async Task Identify_Rejects_A_File_That_Is_Not_An_Image()
        {
            ItemIdentificationResult result = await IdentifyAsync(Answer(3, 12), photo: [1, 2, 3]);

            Assert.IsNull(result.Response);
            Assert.IsFalse(Directory.Exists(_folder));
        }

        [TestMethod]
        public void Prepare_Applies_The_Exif_Rotation_Of_Phone_Photos()
        {
            // bloco EXIF mínimo com orientação 6 (girar 90 graus), logo após o início do JPEG
            byte[] exif =
            [
                0xFF, 0xE1, 0x00, 0x22, (byte)'E', (byte)'x', (byte)'i', (byte)'f', 0, 0,
                (byte)'M', (byte)'M', 0, 42, 0, 0, 0, 8,
                0, 1, 0x01, 0x12, 0, 3, 0, 0, 0, 1, 0, 6, 0, 0,
                0, 0, 0, 0,
            ];
            byte[] jpeg = Jpeg(200, 100);
            byte[] rotated = [.. jpeg[..2], .. exif, .. jpeg[2..]];

            Assert.AreEqual((100, 200), SizeOf(IdentificationPhoto.Prepare(rotated)!));
        }

        [TestMethod]
        public void ResolveFolder_Stays_Outside_The_Application_Folder()
        {
            string root = Path.Combine(Path.GetTempPath(), "xpemuniqueserver");

            Assert.AreEqual(Path.Combine(Path.GetTempPath(), "xpemuniqueserver-data", "identificacoes"),
                IdentificationPhotoStore.ResolveFolder(null, root));
            Assert.AreEqual("/dados/fotos", IdentificationPhotoStore.ResolveFolder("/dados/fotos", root));
        }

        [TestMethod]
        public async Task Identify_Records_The_Answer_And_The_Usage()
        {
            ItemIdentificationResult result = await IdentifyAsync(Answer(3, 12));

            ItemIdentification record = _records.Single();
            Assert.AreEqual(record.Id, result.Item!.IdentificationId);
            Assert.AreEqual(result.PhotoName, record.PhotoName);
            Assert.AreEqual("claude-haiku-5-5", record.Model);
            Assert.AreEqual(100, record.InputTokens);
            StringAssert.Contains(record.ResponseJson, "Valve Steam Deck");
            Assert.IsNull(record.Error);
        }

        [TestMethod]
        public async Task Identify_Records_The_Error_When_The_Call_Fails()
        {
            Mock<ICategoryRepo> categoryRepo = new();
            Mock<IClaudeVisionClient> claude = new();
            claude.Setup(c => c.AskAboutImageAsync(It.IsAny<ClaudeVisionRequest>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new HttpRequestException("sem crédito"));
            ItemIdentificationService service = new(categoryRepo.Object, claude.Object,
                new IdentificationPhotoStore(_folder), Records(), _itemRepo.Object);

            await Assert.ThrowsExactlyAsync<HttpRequestException>(() => service.IdentifyAsync(1, Jpeg(40, 30)));

            Assert.AreEqual("sem crédito", _records.Single().Error);
        }

        [TestMethod]
        public async Task LinkItem_Copies_What_Was_Saved_Only_Once()
        {
            _records.Add(new() { Id = 1, UserId = 1, PhotoName = "a.jpg", CreatedAt = DateTime.UtcNow });
            _itemRepo.Setup(r => r.GetById(1, 50)).ReturnsAsync(new Item
            {
                Id = 50, UserId = 1, Name = "Steam Deck OLED", CategoryId = 3, SubCategoryId = 12,
                AcquisitionDate = new DateOnly(2026, 1, 1), ItemSituationId = 1, AcquisitionTypeId = 1,
                CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow,
            });
            ItemIdentificationService service = new(new Mock<ICategoryRepo>().Object, new Mock<IClaudeVisionClient>().Object,
                new IdentificationPhotoStore(_folder), Records(), _itemRepo.Object);

            Assert.IsFalse((await service.LinkItemAsync(2, 1, 50)).Success); // registro de outro usuário
            Assert.IsFalse((await service.LinkItemAsync(1, 1, 99)).Success); // item que não é dele
            Assert.IsTrue((await service.LinkItemAsync(1, 1, 50)).Success);
            Assert.IsFalse((await service.LinkItemAsync(1, 1, 50)).Success); // já vinculado

            Assert.AreEqual("Steam Deck OLED", _records.Single().FinalName);
            Assert.AreEqual(12, _records.Single().FinalSubCategoryId);
        }

        [TestMethod]
        public async Task Remover_Deletes_Only_The_Photos_And_Records_Of_The_User()
        {
            IdentificationPhotoStore photos = new(_folder);
            string mine = await photos.SaveAsync(Jpeg(10, 10));
            string other = await photos.SaveAsync(Jpeg(10, 10));
            Mock<IItemIdentificationRepo> repo = new();
            repo.Setup(r => r.GetPhotoNamesAsync(1)).ReturnsAsync([mine, "ja-apagada.jpg"]);

            await new IdentificationDataRemover(repo.Object, photos).DeleteAllAsync(1);

            Assert.AreEqual(other, Path.GetFileName(Directory.GetFiles(_folder).Single()));
            repo.Verify(r => r.DeleteAllAsync(1), Times.Once);
        }

        private void AddRecords(int count, int uid, TimeSpan age)
        {
            for (int i = 0; i < count; i++)
                _records.Add(new() { Id = _records.Count + 1, UserId = uid, PhotoName = "a.jpg", CreatedAt = DateTime.UtcNow - age });
        }

        [TestMethod]
        public async Task Identify_Stops_At_The_Daily_Limit()
        {
            AddRecords(ItemIdentificationService.DailyLimit, uid: 1, TimeSpan.FromHours(23));

            ItemIdentificationResult result = await IdentifyAsync(Answer(3, 12));

            Assert.IsTrue(result.LimitReached);
            Assert.IsNull(result.Response); // o modelo não foi chamado
            Assert.IsFalse(Directory.Exists(_folder)); // nem a foto guardada
            Assert.AreEqual(ItemIdentificationService.DailyLimit, _records.Count);
        }

        [TestMethod]
        public async Task Identify_Ignores_Old_Records_And_Other_Users_In_The_Limit()
        {
            AddRecords(ItemIdentificationService.DailyLimit, uid: 1, TimeSpan.FromHours(25));
            AddRecords(ItemIdentificationService.DailyLimit, uid: 2, TimeSpan.Zero);
            AddRecords(ItemIdentificationService.DailyLimit - 1, uid: 1, TimeSpan.Zero);

            ItemIdentificationResult result = await IdentifyAsync(Answer(3, 12));

            Assert.IsFalse(result.LimitReached);
            Assert.IsNotNull(result.Item);
        }

        [TestMethod]
        [DataRow(349, true)]
        [DataRow(350, false)]
        public void Item_Accepts_A_Description_As_Long_As_The_Suggested_One(int length, bool accepted)
        {
            ReqItem item = new()
            {
                Name = "Steam Deck", TechnicalDescription = new string('a', length), AcquisitionDate = new DateOnly(2026, 1, 1),
                SituationId = 1, AcquisitionType = 1, Category = new ReqItemCategory { CategoryId = 3 },
            };

            Assert.AreEqual(accepted, Validator.TryValidateObject(item, new ValidationContext(item), null, validateAllProperties: true));
        }

        /// <summary>Responde no lugar da API e guarda o que foi enviado.</summary>
        private sealed class FakeApi : HttpMessageHandler
        {
            public string? RequestBody { get; private set; }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                RequestBody = await request.Content!.ReadAsStringAsync(cancellationToken);

                const string body = """
                    {"id":"msg_teste","type":"message","role":"assistant","model":"claude-haiku-5-5",
                     "content":[{"type":"text","text":"{\"ok\":true}"}],
                     "stop_reason":"end_turn","stop_sequence":null,
                     "usage":{"input_tokens":11,"output_tokens":7}}
                    """;

                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(body, Encoding.UTF8, "application/json"),
                };
            }
        }
    }
}
