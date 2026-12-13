using SkiaSharp;

namespace InventoryServices.Service
{
    /// <summary>
    /// Miniaturas das fotos dos itens, usadas na listagem. Ficam na subpasta "thumbs" da pasta de imagens
    /// e podem ser apagadas a qualquer momento: são geradas de novo a partir da foto original.
    /// </summary>
    public static class ItemThumbnail
    {
        public const int Size = 160;
        private const int Quality = 75;

        /// <summary>
        /// Devolve a miniatura (JPEG) da imagem, gerando-a se ainda não existir ou se a original for mais nova.
        /// Retorna null se a imagem não existir ou não puder ser lida — a listagem não deve falhar por isso.
        /// </summary>
        public static byte[]? GetOrCreate(string imagesPath, string imageName)
        {
            try
            {
                string sourcePath = Path.Combine(imagesPath, imageName);
                if (!File.Exists(sourcePath)) return null;

                string thumbPath = GetPath(imagesPath, imageName);

                if (File.Exists(thumbPath) && File.GetLastWriteTimeUtc(thumbPath) >= File.GetLastWriteTimeUtc(sourcePath))
                    return File.ReadAllBytes(thumbPath);

                byte[]? thumb = Create(sourcePath);
                if (thumb is null) return null;

                Directory.CreateDirectory(Path.GetDirectoryName(thumbPath)!);

                // grava em um temporário e renomeia, para outra requisição nunca ler um arquivo pela metade
                string tempPath = $"{thumbPath}.{Guid.NewGuid():N}.tmp";
                File.WriteAllBytes(tempPath, thumb);
                File.Move(tempPath, thumbPath, overwrite: true);

                return thumb;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Erro ao gerar miniatura de {imageName}: {ex.Message}");
                return null;
            }
        }

        public static void Delete(string imagesPath, string imageName)
        {
            string thumbPath = GetPath(imagesPath, imageName);

            if (File.Exists(thumbPath)) File.Delete(thumbPath);
        }

        private static string GetPath(string imagesPath, string imageName)
            => Path.Combine(imagesPath, "thumbs", imageName + ".jpg");

        /// <summary>Recorta o centro da imagem em um quadrado, respeitando a rotação EXIF das fotos de celular.</summary>
        private static byte[]? Create(string sourcePath)
        {
            using SKCodec? codec = SKCodec.Create(sourcePath);
            if (codec is null) return null;

            SKImageInfo info = codec.Info;

            // JPEG permite decodificar já reduzido, o que poupa memória com fotos grandes
            float scale = Math.Min(1f, (float)Size / Math.Min(info.Width, info.Height));
            SKSizeI decodeSize = codec.GetScaledDimensions(scale);

            using SKBitmap? source = SKBitmap.Decode(codec, info.WithSize(decodeSize.Width, decodeSize.Height));
            if (source is null) return null;

            SKEncodedOrigin origin = codec.EncodedOrigin;
            float width = source.Width;
            float height = source.Height;
            float side = Math.Min(width, height);

            using SKSurface surface = SKSurface.Create(new SKImageInfo(Size, Size));
            SKCanvas canvas = surface.Canvas;

            // fundo branco para PNG com transparência, já que a miniatura é JPEG
            canvas.Clear(SKColors.White);

            // as transformações abaixo valem para o quadrado central (side x side), já na posição final
            canvas.Scale(Size / side);
            canvas.Concat(Orientation(origin, side));
            canvas.Translate(-(width - side) / 2, -(height - side) / 2);

            using SKImage image = SKImage.FromBitmap(source);
            canvas.DrawImage(image, 0, 0, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));

            using SKImage snapshot = surface.Snapshot();
            using SKData data = snapshot.Encode(SKEncodedImageFormat.Jpeg, Quality);

            return data.ToArray();
        }

        private static SKMatrix Orientation(SKEncodedOrigin origin, float side) => origin switch
        {
            SKEncodedOrigin.TopRight => new SKMatrix(-1, 0, side, 0, 1, 0, 0, 0, 1),
            SKEncodedOrigin.BottomRight => new SKMatrix(-1, 0, side, 0, -1, side, 0, 0, 1),
            SKEncodedOrigin.BottomLeft => new SKMatrix(1, 0, 0, 0, -1, side, 0, 0, 1),
            SKEncodedOrigin.LeftTop => new SKMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1),
            SKEncodedOrigin.RightTop => new SKMatrix(0, -1, side, 1, 0, 0, 0, 0, 1),
            SKEncodedOrigin.RightBottom => new SKMatrix(0, -1, side, -1, 0, side, 0, 0, 1),
            SKEncodedOrigin.LeftBottom => new SKMatrix(0, 1, 0, -1, 0, side, 0, 0, 1),
            _ => SKMatrix.Identity,
        };
    }
}
