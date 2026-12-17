using InventoryRepos.Interfaces;

namespace InventoryServices.Service
{
    /// <summary>
    /// Apaga as identificações e as fotos de um usuário que excluiu a conta. Separado do serviço de
    /// identificação para a exclusão de conta não depender do Claude.
    /// </summary>
    public class IdentificationDataRemover(IItemIdentificationRepo identificationRepo, IdentificationPhotoStore photos)
    {
        public async Task DeleteAllAsync(int uid)
        {
            // fotos antes das linhas: se algo falhar no meio, dá para repetir sem deixar arquivo órfão
            foreach (string photoName in await identificationRepo.GetPhotoNamesAsync(uid))
                photos.Delete(photoName);

            await identificationRepo.DeleteAllAsync(uid);
        }
    }
}
