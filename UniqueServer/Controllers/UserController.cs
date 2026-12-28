using BaseModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.IdentityModel.Tokens;
using UserManagement.Model.Request.User;
using UserManagement.Service;

namespace UniqueServer.Controllers
{
    [Route("[Controller]")]
    [ApiController]
    public class UserController(ILogger<UserController> logger, IUserService userService, IHostEnvironment hostingEnvironment, IJwtTokenService jwtTokenService, IUserDataDeleteService userDataDeleteService, IDataDeletionRequestService dataDeletionRequestService) : BaseController
    {
        [Route("")]
        [HttpPost]
        public async Task<IActionResult> SignUp(ReqUser reqUser) => 
            BuildResponse(await userService.CreateAsync(reqUser));

        [Route("Session")]
        [HttpPost]
        public async Task<IActionResult> SignIn(ReqUserSession reqUserSession)
        {
            var result = await userService.GenerateTokenAsync(reqUserSession);

            if (result.Success)
                logger.LogInformation("SignIn success: {Email} | Source: {Source}", reqUserSession.Email, reqUserSession.Source ?? "unknown");
            else
                logger.LogWarning("SignIn failed: {Email} | Source: {Source} — {Error}", reqUserSession.Email, reqUserSession.Source ?? "unknown", result.Error?.Message);

            return BuildResponse(result);
        }

        [Route("Session/Refresh")]
        [HttpPost]
        public async Task<IActionResult> RefreshToken(ReqRefreshToken reqRefreshToken) => BuildResponse(await userService.RefreshTokenAsync(reqRefreshToken));

        [Route("Session/Google")]
        [HttpPost]
        public async Task<IActionResult> GoogleSignIn(ReqGoogleSignIn reqGoogleSignIn)
        {
            var result = await userService.GoogleAuthAsync(reqGoogleSignIn.IdToken);

            if (result.Success)
                logger.LogInformation("GoogleSignIn success");
            else
                logger.LogWarning("GoogleSignIn failed — {Error}", result.Error?.Message);

            return BuildResponse(result);
        }

        [Route("Session/Google/Start")]
        [HttpGet]
        public async Task<IActionResult> GoogleSignInStart()
        {
            string googleUrl = await userService.GoogleAuthStartAsync();
            return Redirect(googleUrl);
        }

        [Route("Session/Google/Callback")]
        [HttpGet]
        public async Task<IActionResult> GoogleSignInCallback([FromQuery] string? code, [FromQuery] string? error)
        {
            if (!string.IsNullOrEmpty(error) || string.IsNullOrEmpty(code))
            {
                logger.LogWarning("GoogleSignIn callback failed — {Error}", error ?? "cancelled");
                return Redirect($"com.xpem.xpemfinancial://oauth2?error={Uri.EscapeDataString(error ?? "cancelled")}");
            }

            (string appUri, _) = await userService.GoogleAuthCallbackAsync(code);

            if (appUri.Contains("error="))
                logger.LogWarning("GoogleSignIn callback failed — {AppUri}", appUri);
            else
                logger.LogInformation("GoogleSignIn callback success");

            return Redirect(appUri);
        }

        [Route("")]
        [HttpGet]
        [Authorize]
        public async Task<IActionResult> GetUser() => BuildResponse(await userService.GetByIdAsync(Uid));

        [Route("RecoverPassword")]
        [HttpPost]
        public async Task<IActionResult> SendRecoverPasswordEmail(ReqUserEmail reqUserEmail) => BuildResponse(await userService.SendRecoverPasswordEmailAsync(reqUserEmail));

        [ApiExplorerSettings(IgnoreApi = true)]
        [Route("UserDataExclusion")]
        [HttpPost]
        public async Task<IActionResult> UserDataExclusion([FromForm] ReqUserDataExclusion reqUserDataExclusion)
        {
            var resp = await userDataDeleteService.DeleteAsync(reqUserDataExclusion);

            string html = System.IO.File.ReadAllText(Path.Combine(hostingEnvironment.ContentRootPath, "StaticFiles", "UserDataExclusion", "UserDataExclusionConfirmation.html"));

            if (resp.Success)
            {
                html = html.Replace("{{TypeMessage}}", "success");
                html = html.Replace("{{ReturnMessage}}", reqUserDataExclusion.UserAccount is not null
                    ? "Conta e dados de todos os sistemas excluídos com sucesso"
                    : "Dados do XpemBookshelf excluídos com sucesso. Sua conta foi mantida.");
            }
            else
            {
                html = html.Replace("{{TypeMessage}}", "warning");
                html = html.Replace("{{ReturnMessage}}", resp.Error?.Message);
            }

            return base.Content(html, "text/html");
        }

        [Route("DataDeletion")]
        [HttpPost]
        [Authorize]
        public async Task<IActionResult> RequestDataDeletion(ReqDataDeletion reqDataDeletion)
        {
            var result = await dataDeletionRequestService.RequestAsync(Uid, reqDataDeletion);

            if (result.Success)
                logger.LogInformation("DataDeletion requested: uid {Uid}", Uid);

            return BuildResponse(result);
        }

        // GET só mostra o que será apagado: leitores automáticos de link abrem o email e não podem apagar nada
        [ApiExplorerSettings(IgnoreApi = true)]
        [Route("DataDeletion/Confirm/{token}")]
        [HttpGet]
        public async Task<IActionResult> DataDeletionPreview(string token)
        {
            var result = await dataDeletionRequestService.PreviewAsync(token);

            if (!result.Success) return DataDeletionPage(result, _ => string.Empty);

            var preview = (ResDataDeletionPreview)result.Content!;
            string[] names = preview.DeleteAccount
                ? ["Sua conta e todos os dados, de todos os sistemas"]
                : [.. preview.Systems.Select(s => s switch
                {
                    "bookshelf" => "Bookshelf",
                    "financial" => "Financeiro",
                    "inventory" => "Inventário",
                    _ => s
                })];

            string html = System.IO.File.ReadAllText(Path.Combine(hostingEnvironment.ContentRootPath, "StaticFiles", "UserDataExclusion", "DataDeletionConfirm.html"));
            html = html.Replace("{{Items}}", string.Concat(names.Select(n => $"<li>{System.Net.WebUtility.HtmlEncode(n)}</li>")));

            return base.Content(html, "text/html");
        }

        [ApiExplorerSettings(IgnoreApi = true)]
        [Route("DataDeletion/Confirm/{token}")]
        [HttpPost]
        public async Task<IActionResult> ConfirmDataDeletion(string token)
        {
            var result = await dataDeletionRequestService.ConfirmAsync(token);

            if (result.Success)
                logger.LogInformation("DataDeletion executed");

            return DataDeletionPage(result, _ => "Pronto. Seus dados foram excluídos.");
        }

        private ContentResult DataDeletionPage(BaseResp resp, Func<BaseResp, string> successMessage)
        {
            string html = System.IO.File.ReadAllText(Path.Combine(hostingEnvironment.ContentRootPath, "StaticFiles", "UserDataExclusion", "UserDataExclusionConfirmation.html"));

            html = html.Replace("{{TypeMessage}}", resp.Success ? "success" : "warning");
            html = html.Replace("{{ReturnMessage}}", System.Net.WebUtility.HtmlEncode(resp.Success ? successMessage(resp) : resp.Error?.Message));

            return base.Content(html, "text/html");
        }

        [Route("PrivacyPolicy")]
        [HttpGet]
        public IActionResult PrivacyPolicy()
        {
            string html = System.IO.File.ReadAllText(Path.Combine(hostingEnvironment.ContentRootPath, "StaticFiles", "PrivacyPolicy", "Index.html"));

            return base.Content(html, "text/html");
        }

        [ApiExplorerSettings(IgnoreApi = true)]
        [Route("UserDataExclusion")]
        [HttpGet]
        public IActionResult UserDataExclusionBody()
        {
            string html = System.IO.File.ReadAllText(Path.Combine(hostingEnvironment.ContentRootPath, "StaticFiles", "UserDataExclusion", "Index.html"));

            return base.Content(html, "text/html");
        }

        [ApiExplorerSettings(IgnoreApi = true)]
        [Route("RecoverPassword/{token}")]
        [HttpGet]
        public IActionResult RecoverPasswordBody(string token)
        {
            string html = System.IO.File.ReadAllText(Path.Combine(hostingEnvironment.ContentRootPath, "StaticFiles", "RecoverPassword", "Index.html"));

            html = html.Replace("{{token}}", token);

            return base.Content(html, "text/html");
        }

        [ApiExplorerSettings(IgnoreApi = true)]
        [Route("RecoverPassword/{token}")]
        [HttpPost]
        public async Task<IActionResult> RecoverPassword(string token, [FromForm] ReqRecoverPassword reqRecoverPassword)
        {
            string html = System.IO.File.ReadAllText(Path.Combine(hostingEnvironment.ContentRootPath, "StaticFiles", "RecoverPassword", "PasswordUpdated.html"));

            try
            {
                int? uid = jwtTokenService.GetUidFromToken(token);

                html = html.Replace("{{token}}", token);

                if (uid == null)
                    html = html.Replace("{{ReturnMessage}}", "User Not Found");
                else
                {
                    BaseResp bLLResponse = await userService.UpdatePasswordAsync(reqRecoverPassword, Convert.ToInt32(uid));

                    if (bLLResponse.Success)
                        html = html.Replace("{{ReturnMessage}}", bLLResponse.Content?.ToString());
                    else html = html.Replace("{{ReturnMessage}}", bLLResponse.Error?.Message?.ToString());
                }
            }
            catch (SecurityTokenExpiredException)
            {
                html = html.Replace("{{ReturnMessage}}", "Email link expired.");
            }

            return base.Content(html, "text/html");
        }
    }
}
