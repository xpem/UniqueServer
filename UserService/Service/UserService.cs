using BaseModels;
using BaseModels.Configs;
using Google.Apis.Auth;
using System.Text.Json;
using UserManagementService.Model;
using UserManagementService.Model.Request.User;
using UserManagementService.Model.Response;
using UserManagementService.Repo;

namespace UserManagementService.Service
{
    public class UserService(IUserRepo userRepo, IUserHistoricRepo userHistoricRepo,
        ISendRecoverPasswordEmailService sendRecoverPasswordEmailService, IEncryptionService encryptionService,
        IJwtTokenService jwtTokenService, GoogleAuthKeys googleAuthKeys, IPasswordHashService passwordHashService,
        IUserSessionService userSessionService) : IUserService
    {
        static readonly TimeSpan AccessTokenLifetime = TimeSpan.FromDays(15);

        public async Task<BaseResp> CreateAsync(ReqUser reqUser)
        {
            string? validateError = reqUser.Validate();

            if (!string.IsNullOrEmpty(validateError)) return new BaseResp(ErrorCode.InvalidObject, validateError);

            User user = new() { Name = reqUser.Name, Email = reqUser.Email, Password = reqUser.Password, CreatedAt = DateTime.UtcNow, IsGoogleAuth = false };

            string? existingUserMessage = await ValidateExistingUserAsync(user);
            if (existingUserMessage != null) { return new BaseResp(ErrorCode.TryCreateExistingUser, existingUserMessage); }

            if (user.Password != null)
            {
                user.Password = passwordHashService.Hash(user.Password);
                user.PasswordAlgo = PasswordAlgo.Pbkdf2;
            }
            else throw new NullReferenceException("Password do usuario nulo");

            await userRepo.CreateAsync(user);

            ResUser? resUser;

            if (user?.Id is not null)
                resUser = new() { Id = user.Id, Name = user.Name, Email = user.Email, CreatedAt = user.CreatedAt };
            else throw new NullReferenceException("Id do usuário nulo");

            return new BaseResp(resUser);
        }

        public async Task<BaseResp> GoogleAuthAsync(string idToken)
        {
            GoogleJsonWebSignature.Payload payload;

            try
            {
                payload = await GoogleJsonWebSignature.ValidateAsync(idToken, new GoogleJsonWebSignature.ValidationSettings
                {
                    Audience = [googleAuthKeys.clientId]
                });
            }
            catch (InvalidJwtException)
            {
                return new BaseResp(ErrorCode.GoogleAuthNullEmailOrName, "Token do Google inválido");
            }

            string? name = payload.Name;
            string? email = payload.Email;

            if (name is null || email is null)
                return new BaseResp(ErrorCode.GoogleAuthNullEmailOrName, "Conta do google sem email ou nome");

            User? user = await userRepo.GetByEmailAsync(email);

            if (user is null)
            {
                user = new() { Name = name, Email = email, Password = null, CreatedAt = DateTime.UtcNow, IsGoogleAuth = true };
                await userRepo.CreateAsync(user);
            }

            if (!user.IsGoogleAuth)
                return new BaseResp(errorCode: ErrorCode.UserEmailPasswordLoginType, "Email do usuário vinculado à acesso de email e senha");

            string userJwt = jwtTokenService.GenerateToken(user.Id, user.Email, DateTime.UtcNow.Add(AccessTokenLifetime));

            // sessão nova para este login; as sessões de outros dispositivos/apps continuam válidas
            string refreshToken = await userSessionService.CreateSessionAsync(user.Id, "google");

            UserHistoric userHistoric = new() { UserHistoricTypeId = UserHistoricTypeValues.SignInGoogleAuth, CreatedAt = DateTime.UtcNow, UserId = user.Id };

            await userHistoricRepo.AddAsync(userHistoric);

            ResToken resToken = new() { Token = userJwt, RefreshToken = refreshToken };

            return new BaseResp(resToken);
        }

        public Task<string> GoogleAuthStartAsync()
        {
            string url = "https://accounts.google.com/o/oauth2/v2/auth" +
                $"?client_id={Uri.EscapeDataString(googleAuthKeys.clientId)}" +
                $"&redirect_uri={Uri.EscapeDataString(googleAuthKeys.callbackUrl)}" +
                "&response_type=code" +
                "&scope=openid%20email%20profile" +
                "&access_type=offline";

            return Task.FromResult(url);
        }

        public async Task<(string appRedirectUri, string? error)> GoogleAuthCallbackAsync(string code)
        {
            using HttpClient http = new();
            var tokenResp = await http.PostAsync("https://oauth2.googleapis.com/token",
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["code"]          = code,
                    ["client_id"]     = googleAuthKeys.clientId,
                    ["client_secret"] = googleAuthKeys.clientSecret,
                    ["redirect_uri"]  = googleAuthKeys.callbackUrl,
                    ["grant_type"]    = "authorization_code",
                }));

            string tokenBody = await tokenResp.Content.ReadAsStringAsync();

            if (!tokenResp.IsSuccessStatusCode)
                return ($"com.xpem.xpemfinancial://oauth2?error=google_token_exchange_failed", null);

            JsonDocument tokenDoc = JsonDocument.Parse(tokenBody);

            if (!tokenDoc.RootElement.TryGetProperty("id_token", out JsonElement idTokenElem))
                return ($"com.xpem.xpemfinancial://oauth2?error=no_id_token", null);

            string idToken = idTokenElem.GetString()!;

            BaseResp authResp = await GoogleAuthAsync(idToken);

            if (!authResp.Success)
                return ($"com.xpem.xpemfinancial://oauth2?error={Uri.EscapeDataString(authResp.Error?.Message ?? "auth_failed")}", null);

            string json = JsonSerializer.Serialize(authResp.Content);
            JsonDocument resDoc = JsonDocument.Parse(json);
            string? apiToken   = resDoc.RootElement.TryGetProperty("Token", out var t) ? t.GetString() : null;
            string? apiRefresh = resDoc.RootElement.TryGetProperty("RefreshToken", out var r) ? r.GetString() : null;

            if (string.IsNullOrWhiteSpace(apiToken))
                return ($"com.xpem.xpemfinancial://oauth2?error=no_api_token", null);

            string appUri = $"com.xpem.xpemfinancial://oauth2?token={Uri.EscapeDataString(apiToken)}" +
                            (string.IsNullOrWhiteSpace(apiRefresh) ? "" : $"&refreshToken={Uri.EscapeDataString(apiRefresh)}");

            return (appUri, null);
        }

        public async Task<BaseResp> GetByIdAsync(int uid)
        {
            //todo - utilizar tmbm o email?
            User? userResp = await userRepo.GetByIdAsync(uid);

            if (userResp == null)
                return new BaseResp("User not found");

            return new BaseResp(new ResUser() { Id = userResp.Id, Name = userResp.Name, Email = userResp.Email, CreatedAt = userResp.CreatedAt });
        }

        public async Task<BaseResp> SendRecoverPasswordEmailAsync(ReqUserEmail reqUserEmail)
        {
            string? validateError = reqUserEmail.Validate();

            if (!string.IsNullOrEmpty(validateError)) return new BaseResp(ErrorCode.InvalidObject, validateError);

            User? userResp = await userRepo.GetByEmailAsync(reqUserEmail.Email);

            if (userResp != null)
            {
                string token = jwtTokenService.GenerateToken(userResp.Id, userResp.Email, DateTime.UtcNow.AddHours(1));

                try
                {
                    _ = sendRecoverPasswordEmailService.SendEmail(userResp.Email, token);
                }
                catch
                {
                    //gravar um log de erro
                    return new BaseResp(ErrorCode.SendEmailError, "Ocorreu um erro tentando enviar o email!");
                }
            }

            return new BaseResp("Email Sent.");
        }

        public async Task<BaseResp> GenerateTokenAsync(ReqUserSession reqUserSession)
        {
            string? validateError = reqUserSession.Validate();

            if (!string.IsNullOrEmpty(validateError)) return new BaseResp(ErrorCode.InvalidObject, validateError);

            User? userResp = await VerifyPasswordAsync(reqUserSession.Email, reqUserSession.Password);

            if (userResp is null) return new BaseResp(ErrorCode.InvalidUserPasswordLogin, "User/Password incorrect");

            string userJwt = jwtTokenService.GenerateToken(userResp.Id, userResp.Email, DateTime.UtcNow.Add(AccessTokenLifetime));

            // sessão nova para este login; as sessões de outros dispositivos/apps continuam válidas
            string refreshToken = await userSessionService.CreateSessionAsync(userResp.Id, reqUserSession.Source);

            UserHistoric userHistoric = new() { UserHistoricTypeId = UserHistoricTypeValues.SignIn, CreatedAt = DateTime.UtcNow, UserId = userResp.Id };

            await userHistoricRepo.AddAsync(userHistoric);

            ResToken resToken = new() { Token = userJwt, RefreshToken = refreshToken };

            return new BaseResp(resToken);
        }

        public async Task<BaseResp> RefreshTokenAsync(ReqRefreshToken reqRefreshToken)
        {
            string? validateError = reqRefreshToken.Validate();

            if (!string.IsNullOrEmpty(validateError)) return new BaseResp(ErrorCode.InvalidObject, validateError);

            // rotaciona só a sessão dona deste token; as demais sessões do usuário não são tocadas
            UserSessionRotation? rotation = await userSessionService.RotateAsync(reqRefreshToken.RefreshToken);

            User? user = rotation is null ? null : await userRepo.GetByIdAsync(rotation.UserId);

            if (rotation is null || user is null)
                return new BaseResp(ErrorCode.InvalidUserPasswordLogin, "Invalid or expired refresh token");

            string userJwt = jwtTokenService.GenerateToken(user.Id, user.Email, DateTime.UtcNow.Add(AccessTokenLifetime));

            ResToken resToken = new() { Token = userJwt, RefreshToken = rotation.RefreshToken };

            return new BaseResp(resToken);
        }

        public async Task<BaseResp> UpdatePasswordAsync(ReqRecoverPassword reqRecoverPassword, int uid)
        {
            try
            {
                string? validateError = reqRecoverPassword.Validate();

                if (string.IsNullOrEmpty(validateError) && reqRecoverPassword.Password != reqRecoverPassword.PasswordConfirmation)
                    validateError = "Invalid password Confirmation";

                if (!string.IsNullOrEmpty(validateError)) return new BaseResp(ErrorCode.InvalidPasswordConfirmation, validateError);

                User? user = await userRepo.GetByIdAsync(uid);

                if (user != null)
                {
                    user.Password = passwordHashService.Hash(reqRecoverPassword.Password);
                    user.PasswordAlgo = PasswordAlgo.Pbkdf2;

                    await userRepo.UpdateAsync(user);

                    // senha trocada: todos os dispositivos/apps precisam logar de novo
                    await userSessionService.RevokeAllAsync(user.Id);

                    UserHistoric userHistoric = new() { UserHistoricTypeId = UserHistoricTypeValues.PasswordChanged, CreatedAt = DateTime.UtcNow, UserId = user.Id };

                    await userHistoricRepo.AddAsync(userHistoric);

                    return new BaseResp("Password Updated.");
                }
                else throw new Exception("Invalid User, uid:" + uid);
            }
            catch { throw; }
        }

        /// <summary>
        /// Verifica email/senha suportando dois formatos: o hash novo (Pbkdf2) e o
        /// legado reversível (AES). Login legado bem-sucedido migra a senha para o
        /// hash novo nesse mesmo momento — transparente para o usuário, sem reset forçado.
        /// </summary>
        public async Task<User?> VerifyPasswordAsync(string email, string password)
        {
            User? user = await userRepo.GetByEmailAsync(email);

            if (user is null || string.IsNullOrEmpty(user.Password))
                return null;

            if (user.PasswordAlgo == PasswordAlgo.Pbkdf2)
                return passwordHashService.Verify(password, user.Password) ? user : null;

            string decryptedLegacyPassword;
            try
            {
                decryptedLegacyPassword = encryptionService.Decrypt(user.Password);
            }
            catch
            {
                return null;
            }

            if (decryptedLegacyPassword != password)
                return null;

            // Migração transparente: a senha legada confere, então já troca para o hash novo.
            user.Password = passwordHashService.Hash(password);
            user.PasswordAlgo = PasswordAlgo.Pbkdf2;
            await userRepo.UpdateAsync(user);

            return user;
        }

        protected async Task<string?> ValidateExistingUserAsync(User user)
        {
            User? userResp = await userRepo.GetByEmailAsync(user.Email);

            if (userResp != null)
            {
                if (userResp.Email.Equals(user.Email))
                    return "User Email already exists.";
            }

            return null;
        }
    }
}