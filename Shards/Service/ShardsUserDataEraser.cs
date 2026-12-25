using BaseModels;
using Shards.Repo;

namespace Shards.Service
{
    public class ShardsUserDataEraser(IShardsDataRepo shardsDataRepo) : IUserDataEraser
    {
        public string System => "shards";

        public Task DeleteAllAsync(int uid) => shardsDataRepo.DeleteAllAsync(uid);
    }
}
