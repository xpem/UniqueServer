using InventoryRepos.Interfaces;

namespace InventoryServices.Service
{
    /// <summary>Apaga os dados do inventário e as fotos dos itens de um usuário que excluiu a conta.</summary>
    public class InventoryDataRemover(IInventoryDataRepo inventoryDataRepo, string imagesPath)
    {
        public async Task DeleteAllAsync(int uid)
        {
            // fotos antes das linhas: se algo falhar no meio, dá para repetir sem deixar arquivo órfão
            foreach (string imageName in await inventoryDataRepo.GetImageNamesAsync(uid))
            {
                string path = Path.Combine(imagesPath, imageName);
                if (File.Exists(path)) File.Delete(path);

                ItemThumbnail.Delete(imagesPath, imageName);
            }

            await inventoryDataRepo.DeleteAllAsync(uid);
        }
    }
}
