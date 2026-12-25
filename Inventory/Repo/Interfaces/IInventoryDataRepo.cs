namespace Inventory.Repo.Interfaces
{
    public interface IInventoryDataRepo
    {
        /// <summary>Nomes dos arquivos de foto de todos os itens do usuário, inclusive os inativos.</summary>
        Task<List<string>> GetImageNamesAsync(int uid);

        /// <summary>Apaga itens, categorias próprias e históricos do usuário. As identificações ficam com o IdentificationDataRemover.</summary>
        Task DeleteAllAsync(int uid);
    }
}
