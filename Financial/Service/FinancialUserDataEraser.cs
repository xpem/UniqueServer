using BaseModels;
using Financial.Repo;

namespace Financial.Service
{
    public class FinancialUserDataEraser(IFinancialDataRepo financialDataRepo) : IUserDataEraser
    {
        public string System => "financial";

        public Task DeleteAllAsync(int uid) => financialDataRepo.DeleteAllAsync(uid);
    }
}
