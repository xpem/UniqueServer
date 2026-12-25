using BaseModels;

namespace Inventory.Service
{
    public class InventoryUserDataEraser(IdentificationDataRemover identificationDataRemover, InventoryDataRemover inventoryDataRemover) : IUserDataEraser
    {
        public string System => "inventory";

        public async Task DeleteAllAsync(int uid)
        {
            await identificationDataRemover.DeleteAllAsync(uid);
            await inventoryDataRemover.DeleteAllAsync(uid);
        }
    }
}
