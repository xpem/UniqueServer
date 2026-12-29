using System.Text.Json.Serialization;

namespace Shards.Model.DTO
{
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public enum MissionType
    {
        FirstPickaxe = 1,
        Specialization = 2,
        OperationalExpansion = 3,
        FirstGem = 4,
        CartTraining = 5,
        CartUpgrade = 6,
        OpenWorkshop = 7,
        FirstPolish = 8,
        FirstFacet = 9,
        Diversification = 10,
        Collector = 11,
        PolishBatch = 12,
        FullSet = 13,
        FacetBatch = 14,
        ThirdMine = 15,
        FullCart = 16,
        DoubleLuck = 17,
        FirstAttack = 18,
        VaultOpened = 19,
        Extractor = 20,
        DoubleDropTraining = 21,
        CartLevel3 = 22,
        OpenDeposits = 23,
        NameMine = 24,
        MaxEnergyTraining = 25,
        DepositDepleted = 26,
        GemAttackTraining = 27,
        MaxExploreTraining = 28,
        CartLevel6 = 29,
        AlchemyTraining = 30,
        FirstBrew = 31,
        FirstPotion = 32,
        AncestralBrew = 33,
        CartLevel2 = 34,
        IncursionTraining = 35,
        FirstIncursion = 36,
        RouteCleared = 37,
        GolemCapacityTraining = 38,
        VeinTraining = 39,
        VeinUpgrade = 40,
    }
}
