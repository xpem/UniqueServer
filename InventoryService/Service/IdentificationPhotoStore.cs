namespace InventoryServices.Service
{
    /// <summary>
    /// Guarda as fotos usadas nas identificações. Elas servem de material de teste: ficam fora da pasta
    /// publicada (o deploy a apaga) e não têm limpeza automática.
    /// </summary>
    public class IdentificationPhotoStore(string folder)
    {
        public string Folder { get; } = folder;

        /// <summary>Grava a foto e devolve o nome do arquivo.</summary>
        public async Task<string> SaveAsync(byte[] jpeg, CancellationToken cancellationToken = default)
        {
            Directory.CreateDirectory(Folder);

            string fileName = $"{Guid.NewGuid():N}.jpg";
            string path = Path.Combine(Folder, fileName);

            // grava em um temporário e renomeia, para o backup nunca copiar um arquivo pela metade
            string tempPath = path + ".tmp";
            await File.WriteAllBytesAsync(tempPath, jpeg, cancellationToken);
            File.Move(tempPath, path);

            return fileName;
        }

        public void Delete(string fileName)
        {
            string path = Path.Combine(Folder, fileName);

            if (File.Exists(path)) File.Delete(path);
        }

        /// <summary>Pasta configurada ou, sem configuração, "{pasta da aplicação}-data/identificacoes", ao lado dela.</summary>
        public static string ResolveFolder(string? configured, string contentRootPath)
        {
            if (!string.IsNullOrWhiteSpace(configured)) return configured;

            string root = Path.TrimEndingDirectorySeparator(contentRootPath);

            return Path.Combine(Path.GetDirectoryName(root) ?? root, $"{Path.GetFileName(root)}-data", "identificacoes");
        }
    }
}
