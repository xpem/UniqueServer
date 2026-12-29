using Anthropic;
using Bookshelf.Repo;
using Bookshelf.Service;
using ClaudeService;
using Financial.Repo;
using Financial.Service;
using Inventory.Service;
using Inventory.Repo;
using Inventory.Repo.Interfaces;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Shards.Model.Config;
using Shards.Model.Rules;
using Shards.Repo;
using Shards.Service;
using System.Threading.RateLimiting;
using UserManagement.Repo;
using UserManagement.Service;

namespace UniqueServer
{
    public static class BuilderServicesCollection
    {
        public static string GetConfigValue(IConfiguration Configuration, string key)
            => Configuration[key] ?? throw new ArgumentNullException(nameof(key));

        public static IServiceCollection AddDbContexts(this IServiceCollection services, IConfiguration Configuration)
        {
            string? inventoryConn = GetConfigValue(Configuration, "ConnectionStrings:InventoryConn");
            string? bookshelfConn = GetConfigValue(Configuration, "ConnectionStrings:BookshelfConn");
            string? userManagementfConn = GetConfigValue(Configuration, "ConnectionStrings:UserManagementConn");
            string? financialConn = GetConfigValue(Configuration, "ConnectionStrings:FinancialConn");
            string? shardsConn = GetConfigValue(Configuration, "ConnectionStrings:ShardsConn");

            services.AddDbContextFactory<BookshelfDbCtx>(options => options.UseNpgsql(bookshelfConn,
                options => options.EnableRetryOnFailure(
                    maxRetryCount: 5,
                    maxRetryDelay: System.TimeSpan.FromSeconds(30),
                    errorCodesToAdd: null)));

            services.AddDbContextFactory<InventoryDbCtx>(options => options.UseNpgsql(inventoryConn,
                options => options.EnableRetryOnFailure(
                    maxRetryCount: 5,
                    maxRetryDelay: System.TimeSpan.FromSeconds(30),
                    errorCodesToAdd: null)));

            services.AddDbContextFactory<FinancialDbctx>(options => options.UseNpgsql(financialConn,
                options => options.EnableRetryOnFailure(
                    maxRetryCount: 5,
                    maxRetryDelay: System.TimeSpan.FromSeconds(30),
                    errorCodesToAdd: null)));

            services.AddDbContextFactory<ShardsDbctx>(options => options.UseNpgsql(shardsConn,
                options => options.EnableRetryOnFailure(
                    maxRetryCount: 5,
                    maxRetryDelay: System.TimeSpan.FromSeconds(30),
                    errorCodesToAdd: null)));

            services.AddDbContextFactory<UserManagementDbCtx>(options => options.UseNpgsql(userManagementfConn,
                options => options.EnableRetryOnFailure(
                    maxRetryCount: 5,
                    maxRetryDelay: System.TimeSpan.FromSeconds(30),
                    errorCodesToAdd: null)));

            return services;
        }

        public static IServiceCollection AddRepos(this IServiceCollection services, IConfiguration Configuration)
        {
            //bookshelf
            services.AddScoped<IBookRepo, BookRepo>();
            services.AddScoped<IBookHistoricRepo, BookHistoricRepo>();

            //usermanagement
            services.AddScoped<IUserRepo, UserRepo>();
            services.AddScoped<IUserHistoricRepo, UserHistoricRepo>();
            services.AddScoped<IUserSessionRepo, UserSessionRepo>();

            //inventory
            services.AddScoped<ISubCategoryRepo, SubCategoryRepo>();
            services.AddScoped<ICategoryRepo, CategoryRepo>();
            services.AddScoped<IAcquisitionTypeRepo, AcquisitionTypeRepo>();
            services.AddScoped<IItemSituationRepo, ItemSituationRepo>();
            services.AddScoped<IItemRepo, ItemRepo>();
            services.AddScoped<IItemHistoricRepo, ItemHistoricRepo>();
            services.AddScoped<IItemIdentificationRepo, ItemIdentificationRepo>();
            services.AddScoped<ICategoryHistoricRepo, CategoryHistoricRepo>();
            services.AddScoped<ISubCategoryHistoricRepo, SubCategoryHistoricRepo>();

            //financial
            services.AddScoped<ITransactionCategoryRepo, TransactionCategoryRepo>();
            services.AddScoped<ITransactionRepo, TransactionRepo>();
            services.AddScoped<IAccountRepo, AccountRepo>();
            services.AddScoped<IRecurringRuleRepo, RecurringRuleRepo>();
            services.AddScoped<IFinancialHistoricRepo, FinancialHistoricRepo>();

            //shards

            //mob

            return services;

        }

        public static IServiceCollection AddServices(this IServiceCollection services, IConfiguration Configuration)
        {
            #region User

            services.AddScoped<IUserService, UserService>();
            services.AddScoped<IUserDataDeleteService, UserDataDeleteService>();
            services.AddScoped<IUserDataRemover, UserDataRemover>();
            services.AddScoped<IInventoryDataRepo, InventoryDataRepo>();
            services.AddScoped<IFinancialDataRepo, FinancialDataRepo>();
            services.AddScoped<IShardsDataRepo, ShardsDataRepo>();

            // mesma pasta usada pelo InventoryController
            services.AddScoped(provider => new InventoryDataRemover(
                provider.GetRequiredService<IInventoryDataRepo>(),
                Path.Combine(provider.GetRequiredService<IHostEnvironment>().ContentRootPath, "StaticFiles", "ItemsImages")));

            // um por módulo, chamados nesta ordem pelo UserDataRemover na exclusão da conta
            services.AddScoped<BaseModels.IUserDataEraser, BookshelfUserDataEraser>();
            services.AddScoped<BaseModels.IUserDataEraser, FinancialUserDataEraser>();
            services.AddScoped<BaseModels.IUserDataEraser, InventoryUserDataEraser>();
            services.AddScoped<BaseModels.IUserDataEraser, ShardsUserDataEraser>();

            services.AddScoped<IDataDeletionRequestRepo, DataDeletionRequestRepo>();
            services.AddScoped<IDataDeletionRequestService, DataDeletionRequestService>();
            services.AddScoped<IUserSessionService, UserSessionService>(); // usa o TimeProvider registrado em "shards"

            services.AddSingleton(new BaseModels.Configs.GoogleAuthKeys(
                GetConfigValue(Configuration, "GoogleAuth:ClientId"),
                GetConfigValue(Configuration, "GoogleAuth:ClientSecret"),
                GetConfigValue(Configuration, "GoogleAuth:CallbackUrl")));

            services.AddScoped<ISendRecoverPasswordEmailService, SendRecoverPasswordEmailService>(p =>
            new SendRecoverPasswordEmailService(
                new BaseModels.Configs.SendEmailKeys(
                    GetConfigValue(Configuration, "SendEmailKeys:Host"),
                    GetConfigValue(Configuration, "SendEmailKeys:SenderEmail"),
                    GetConfigValue(Configuration, "SendEmailKeys:SenderPassword"),
                    GetConfigValue(Configuration, "SendEmailKeys:Url")
                    )));

            services.AddScoped<IDataDeletionEmailService, DataDeletionEmailService>(p =>
            new DataDeletionEmailService(
                new BaseModels.Configs.SendEmailKeys(
                    GetConfigValue(Configuration, "SendEmailKeys:Host"),
                    GetConfigValue(Configuration, "SendEmailKeys:SenderEmail"),
                    GetConfigValue(Configuration, "SendEmailKeys:SenderPassword"),
                    GetConfigValue(Configuration, "SendEmailKeys:Url")
                    )));

            services.AddScoped<IEncryptionService, EncryptionService>(p =>
            new EncryptionService(
                GetConfigValue(Configuration, "Encryption:Key32"),
                GetConfigValue(Configuration, "Encryption:IV16")
                ));

            services.AddScoped<IJwtTokenService, JwtTokenService>(p => new JwtTokenService(GetConfigValue(Configuration, "JwtKey")));

            services.AddSingleton<IPasswordHashService, PasswordHashService>();

            #endregion

            #region bookshelf

            services.AddScoped<IBookService, BookService>();
            services.AddScoped<IBookHistoricService, BookHistoricService>();

            #endregion

            #region inventory

            services.AddScoped<ICategoryService, CategoryService>();
            services.AddScoped<ISubCategoryService, SubCategoryService>();
            services.AddScoped<IAcquisitionTypeService, AcquisitionTypeService>();
            services.AddScoped<IItemSituationService, ItemSituationService>();
            services.AddScoped<IItemService, ItemService>();
            services.AddScoped<IItemHistoricService, ItemHistoricService>();
            services.AddScoped<ICategoryHistoricService, CategoryHistoricService>();
            services.AddScoped<ISubCategoryHistoricService, SubCategoryHistoricService>();
            services.AddScoped<ITransactionCategoryService, TransactionCategoryService>();

            #endregion

            #region financial

            services.AddScoped<FinancialInitDbService, FinancialInitDbService>();
            services.AddScoped<IAccountService, AccountService>();
            services.AddScoped<ITransactionService, TransactionService>();
            services.AddScoped<IRecurringRuleService, RecurringRuleService>();
            services.AddScoped<IFinancialHistoricService, FinancialHistoricService>();

            #endregion

            #region shards

            services.AddOptions<GameBalanceOptions>().Bind(Configuration.GetSection(GameBalanceOptions.SectionName)).ValidateOnStart();
            services.AddSingleton<Microsoft.Extensions.Options.IValidateOptions<GameBalanceOptions>, GameBalanceOptionsValidator>();
            services.AddOptions<NicknameOptions>().Bind(Configuration.GetSection(NicknameOptions.SectionName));
            services.AddSingleton(TimeProvider.System);
            services.AddSingleton(Random.Shared);
            services.AddSingleton<GameRules>();
            services.AddSingleton<ShardsMapper>();
            services.AddScoped<IPlayerService, PlayerService>();
            services.AddScoped<IMineService, MineService>();
            services.AddScoped<IVeinService, VeinService>();
            services.AddScoped<IInventoryService, InventoryService>();
            services.AddScoped<IWorkshopService, WorkshopService>();
            services.AddScoped<IPotionService, PotionService>();
            services.AddScoped<IDailyService, DailyService>();
            services.AddScoped<ICollectionService, CollectionService>();
            services.AddScoped<IDepositService, DepositService>();
            services.AddScoped<IIncursionService, IncursionService>();
            services.AddScoped<IGolemWorldService, GolemWorldService>();
            services.AddScoped<INicknameService, NicknameService>();
            services.AddScoped<IPlayerSkillService, PlayerSkillService>();
            services.AddScoped<IPlayerMissionService, PlayerMissionService>();

            #endregion

            #region mob


            #endregion

            #region claude

            services.AddOptions<ClaudeOptions>().Bind(Configuration.GetSection(ClaudeOptions.SectionName));

            // o padrão do SDK espera 10 minutos; quem está cadastrando um item não
            services.AddSingleton(provider => new AnthropicClient
            {
                ApiKey = provider.GetRequiredService<IOptions<ClaudeOptions>>().Value.ApiKey,
                Timeout = TimeSpan.FromSeconds(60),
                MaxRetries = 1,
            });

            services.AddSingleton<IClaudeVisionClient>(provider => new ClaudeVisionClient(
                provider.GetRequiredService<AnthropicClient>(),
                provider.GetRequiredService<IOptions<ClaudeOptions>>().Value));

            services.AddSingleton(provider => new IdentificationPhotoStore(IdentificationPhotoStore.ResolveFolder(
                Configuration["Identification:ImagesPath"],
                provider.GetRequiredService<IHostEnvironment>().ContentRootPath)));

            services.AddScoped<IItemIdentificationService, ItemIdentificationService>();

            services.AddScoped<IdentificationDataRemover>();

            #endregion

            return services;
        }

        public static IServiceCollection AddLimiterRules(this IServiceCollection services)
        {
            services.AddRateLimiter(options => options.AddShardsPolicy().AddFixedWindowLimiter(policyName: "fixed", options =>
            {
                options.PermitLimit = 8;
                options.Window = TimeSpan.FromSeconds(12);
                options.QueueProcessingOrder = System.Threading.RateLimiting.QueueProcessingOrder.OldestFirst;
                options.QueueLimit = 4;
            }).OnRejected = async (context, token) =>
            {
                context.HttpContext.Response.StatusCode = 429;

                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                {
                    await context.HttpContext.Response.WriteAsync(
                        $"Too many requests. Please try again after {retryAfter.TotalMinutes} minute(s).", cancellationToken: token
                        );
                }
                else
                {
                    await context.HttpContext.Response.WriteAsync("Too many requests. Please try again later", cancellationToken: token);
                }
            }
            );

            return services;
        }
    }
}
