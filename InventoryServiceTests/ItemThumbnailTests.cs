using InventoryBLL.Interfaces;
using InventoryModels.DTOs;
using InventoryModels.Res.Item;
using InventoryRepos.Interfaces;
using InventoryServices.Service;
using Moq;
using SkiaSharp;

namespace InventoryBLL.Tests
{
    [TestClass()]
    public class ItemThumbnailTests
    {
        private string imagesPath = null!;

        [TestInitialize]
        public void Setup()
        {
            imagesPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(imagesPath);
        }

        [TestCleanup]
        public void Cleanup() => Directory.Delete(imagesPath, recursive: true);

        /// <summary>Cantos na ordem: superior esquerdo, superior direito, inferior esquerdo, inferior direito.</summary>
        [TestMethod()]
        [DataRow(1, "RGBY")]
        [DataRow(2, "GRYB")]
        [DataRow(3, "YBGR")]
        [DataRow(4, "BYRG")]
        [DataRow(5, "RBGY")]
        [DataRow(6, "BRYG")]
        [DataRow(7, "YGBR")]
        [DataRow(8, "GYRB")]
        public void GetOrCreate_Crops_Center_Square_And_Applies_Exif_Orientation(int orientation, string corners)
        {
            SaveQuadrantsJpeg("foto.jpg", 800, 400, orientation);

            byte[]? thumbnail = ItemThumbnail.GetOrCreate(imagesPath, "foto.jpg");

            Assert.IsNotNull(thumbnail);
            using SKBitmap bitmap = SKBitmap.Decode(thumbnail);
            Assert.AreEqual(ItemThumbnail.Size, bitmap.Width);
            Assert.AreEqual(ItemThumbnail.Size, bitmap.Height);

            int near = 20;
            int far = ItemThumbnail.Size - 20;
            string actual = string.Concat(
                ColorName(bitmap.GetPixel(near, near)),
                ColorName(bitmap.GetPixel(far, near)),
                ColorName(bitmap.GetPixel(near, far)),
                ColorName(bitmap.GetPixel(far, far)));

            Assert.AreEqual(corners, actual);
        }

        [TestMethod()]
        public void GetOrCreate_Returns_Null_For_Missing_Or_Invalid_Image()
        {
            File.WriteAllBytes(Path.Combine(imagesPath, "vazia.jpg"), []);

            Assert.IsNull(ItemThumbnail.GetOrCreate(imagesPath, "nao-existe.jpg"));
            Assert.IsNull(ItemThumbnail.GetOrCreate(imagesPath, "vazia.jpg"));
        }

        [TestMethod()]
        public void GetOrCreate_Regenerates_When_Image_Is_Replaced_And_Delete_Removes_Thumbnail()
        {
            SaveQuadrantsJpeg("foto.jpg", 400, 400, 1);
            byte[]? first = ItemThumbnail.GetOrCreate(imagesPath, "foto.jpg");

            SaveQuadrantsJpeg("foto.jpg", 400, 400, 3);
            File.SetLastWriteTimeUtc(Path.Combine(imagesPath, "foto.jpg"), DateTime.UtcNow.AddSeconds(5));
            byte[]? second = ItemThumbnail.GetOrCreate(imagesPath, "foto.jpg");

            CollectionAssert.AreNotEqual(first, second);

            ItemThumbnail.Delete(imagesPath, "foto.jpg");
            Assert.AreEqual(0, Directory.GetFiles(Path.Combine(imagesPath, "thumbs")).Length);
        }

        [TestMethod()]
        public async Task GetAsync_Fills_Thumbnail_Only_For_Items_With_Image()
        {
            SaveQuadrantsJpeg("foto.jpg", 400, 400, 1);

            var mockItemRepo = new Mock<IItemRepo>();
            mockItemRepo.Setup(x => x.GetAsync(1, 1, 20)).ReturnsAsync(
            [
                NewItem(1, "foto.jpg"),
                NewItem(2, null),
                NewItem(3, "nao-existe.jpg"),
            ]);

            var service = new ItemService(Mock.Of<IItemSituationRepo>(), Mock.Of<ICategoryRepo>(),
                Mock.Of<ISubCategoryRepo>(), Mock.Of<IAcquisitionTypeRepo>(), mockItemRepo.Object,
                Mock.Of<IItemHistoricService>());

            var response = await service.GetAsync(1, 1, imagesPath);

            var items = (List<ResItem>)response.Content!;
            Assert.AreEqual(3, items.Count);
            Assert.IsNotNull(items[0].ThumbnailBase64);
            Assert.IsNull(items[1].ThumbnailBase64);
            Assert.IsNull(items[2].ThumbnailBase64);
        }

        private static Item NewItem(int id, string? image) => new()
        {
            Id = id,
            Name = "Item",
            Image1 = image,
            UserId = 1,
            CategoryId = 1,
            ItemSituationId = 1,
            AcquisitionTypeId = 1,
            AcquisitionDate = new DateOnly(2026, 1, 1),
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        };

        private static string ColorName(SKColor color) => (color.Red > 128, color.Green > 128, color.Blue > 128) switch
        {
            (true, false, false) => "R",
            (false, true, false) => "G",
            (false, false, true) => "B",
            (true, true, false) => "Y",
            _ => "?",
        };

        private void SaveQuadrantsJpeg(string fileName, int width, int height, int orientation)
        {
            using SKBitmap bitmap = new(width, height);
            using (SKCanvas canvas = new(bitmap))
            {
                using SKPaint paint = new();
                SKColor[] colors = [new(255, 0, 0), new(0, 255, 0), new(0, 0, 255), new(255, 255, 0)];

                for (int i = 0; i < 4; i++)
                {
                    paint.Color = colors[i];
                    canvas.DrawRect((i % 2) * width / 2, (i / 2) * height / 2, width / 2, height / 2, paint);
                }
            }

            using SKData data = bitmap.Encode(SKEncodedImageFormat.Jpeg, 90);
            byte[] jpeg = data.ToArray();

            // segmento APP1 com um EXIF mínimo, contendo só a tag de orientação (0x0112)
            byte[] exif =
            [
                0xFF, 0xE1, 0x00, 0x22,
                (byte)'E', (byte)'x', (byte)'i', (byte)'f', 0x00, 0x00,
                (byte)'M', (byte)'M', 0x00, 0x2A, 0x00, 0x00, 0x00, 0x08,
                0x00, 0x01,
                0x01, 0x12, 0x00, 0x03, 0x00, 0x00, 0x00, 0x01, 0x00, (byte)orientation, 0x00, 0x00,
                0x00, 0x00, 0x00, 0x00,
            ];

            File.WriteAllBytes(Path.Combine(imagesPath, fileName), [.. jpeg[..2], .. exif, .. jpeg[2..]]);
        }
    }
}
