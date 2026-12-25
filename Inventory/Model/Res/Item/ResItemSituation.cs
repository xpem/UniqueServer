using Inventory.Model.DTOs;
using Inventory.Model.Res.Bases;

namespace Inventory.Model.Res.Item
{
    public record ResItemSituation : ResTextTypeBase
    {
        public required SituationType Type { get; set; }

        public int Quantity { get; set; } = 0;
    }
}
