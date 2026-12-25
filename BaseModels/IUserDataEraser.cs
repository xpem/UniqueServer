namespace BaseModels
{
    /// <summary>
    /// Apaga os dados de um usuário em um módulo. Cada módulo implementa a sua e a registra no host;
    /// o UserManagement chama todas sem conhecer os módulos. Precisa poder ser repetida se falhar no meio.
    /// </summary>
    public interface IUserDataEraser
    {
        /// <summary>Nome do sistema, o mesmo usado no pedido de exclusão, ex: "bookshelf".</summary>
        string System { get; }

        Task DeleteAllAsync(int uid);
    }
}
