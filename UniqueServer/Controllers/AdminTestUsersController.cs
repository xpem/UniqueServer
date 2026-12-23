using Microsoft.AspNetCore.Mvc;
using UserManagementService.Model.Request.User;
using UserManagementService.Service;

namespace UniqueServer.Controllers
{
    /// <summary>
    /// Ferramenta para apagar contas de teste, feita para rodar local e não ir para a produção.
    /// Só responde com a configuração "AdminCleanup:Key" (32 caracteres ou mais), enviada no cabeçalho
    /// X-Admin-Key. Sem a configuração, devolve 404.
    /// </summary>
    [Route("Admin/TestUsers")]
    [ApiController]
    [ApiExplorerSettings(IgnoreApi = true)]
    public class AdminTestUsersController(ILogger<AdminTestUsersController> logger, IConfiguration configuration,
        ITestUserCleanupService testUserCleanupService) : BaseController
    {
        const string KeyHeader = "X-Admin-Key";

        [HttpGet]
        public async Task<IActionResult> Search([FromHeader(Name = KeyHeader)] string? adminKey, [FromQuery] string? emailContains)
            => Deny(adminKey) ?? BuildResponse(await testUserCleanupService.SearchAsync(emailContains));

        [HttpPost("Delete")]
        public async Task<IActionResult> Delete([FromHeader(Name = KeyHeader)] string? adminKey, ReqTestUsersDeletion reqTestUsersDeletion)
            => Deny(adminKey) ?? BuildResponse(await testUserCleanupService.DeleteAsync(reqTestUsersDeletion));

        private IActionResult? Deny(string? adminKey)
        {
            string? configuredKey = configuration["AdminCleanup:Key"];

            if (!TestUserCleanupService.IsEnabled(configuredKey)) return NotFound();

            if (TestUserCleanupService.KeyMatches(configuredKey, adminKey)) return null;

            logger.LogWarning("TestUserCleanup: request with invalid admin key");
            return Unauthorized();
        }
    }
}
