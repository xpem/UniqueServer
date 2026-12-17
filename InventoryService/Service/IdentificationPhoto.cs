using SkiaSharp;

namespace InventoryServices.Service
{
    /// <summary>Prepara a foto enviada para identificação: JPEG, na posição certa e sem passar de <see cref="MaxSide"/>.</summary>
    public static class IdentificationPhoto
    {
        public const int MaxSide = 1568;
        private const int Quality = 85;

        // um arquivo pequeno pode declarar uma imagem enorme e esgotar a memória ao ser aberto
        private const long MaxPixels = 50_000_000;

        /// <summary>Retorna null se o conteúdo não for uma imagem que dê para ler.</summary>
        public static byte[]? Prepare(byte[] photo)
        {
            if (photo.Length == 0) return null;

            using SKData input = SKData.CreateCopy(photo);
            using SKCodec? codec = SKCodec.Create(input);
            if (codec is null || (long)codec.Info.Width * codec.Info.Height > MaxPixels) return null;

            using SKBitmap? source = SKBitmap.Decode(codec);
            if (source is null) return null;

            SKEncodedOrigin origin = codec.EncodedOrigin;
            float scale = Math.Min(1f, (float)MaxSide / Math.Max(source.Width, source.Height));
            int width = Math.Max(1, (int)Math.Round(source.Width * scale));
            int height = Math.Max(1, (int)Math.Round(source.Height * scale));

            // nas rotações de 90 graus a largura e a altura trocam de lugar
            if (origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom)
                (width, height) = (height, width);

            using SKSurface surface = SKSurface.Create(new SKImageInfo(width, height));
            SKCanvas canvas = surface.Canvas;

            // fundo branco para PNG com transparência
            canvas.Clear(SKColors.White);
            canvas.Concat(Orientation(origin, width, height));
            canvas.Scale(scale);

            using SKImage image = SKImage.FromBitmap(source);
            canvas.DrawImage(image, 0, 0, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));

            using SKImage snapshot = surface.Snapshot();
            using SKData output = snapshot.Encode(SKEncodedImageFormat.Jpeg, Quality);

            return output.ToArray();
        }

        /// <summary>Aplica a rotação EXIF das fotos de celular; width e height são as da imagem final.</summary>
        private static SKMatrix Orientation(SKEncodedOrigin origin, int width, int height) => origin switch
        {
            SKEncodedOrigin.TopRight => new SKMatrix(-1, 0, width, 0, 1, 0, 0, 0, 1),
            SKEncodedOrigin.BottomRight => new SKMatrix(-1, 0, width, 0, -1, height, 0, 0, 1),
            SKEncodedOrigin.BottomLeft => new SKMatrix(1, 0, 0, 0, -1, height, 0, 0, 1),
            SKEncodedOrigin.LeftTop => new SKMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1),
            SKEncodedOrigin.RightTop => new SKMatrix(0, -1, width, 1, 0, 0, 0, 0, 1),
            SKEncodedOrigin.RightBottom => new SKMatrix(0, -1, width, -1, 0, height, 0, 0, 1),
            SKEncodedOrigin.LeftBottom => new SKMatrix(0, 1, 0, -1, 0, height, 0, 0, 1),
            _ => SKMatrix.Identity,
        };
    }
}
