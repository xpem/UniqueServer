using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Security.Cryptography;
using UserManagementService.Service;

namespace UserManagementRepoTests.Functions
{
    [TestClass()]
    public class JwtFunctionsTests
    {
        [TestMethod()]
        public void GenerateValidateTokenTest()
        {
            try
            {
                //string configName = "JwtKey";

                ////https://generate-random.org/encryption-key-generator?count=1&bytes=32&cipher=aes-256-cbc&string=&password=
                string configValue = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));
                //Configuration config = ConfigurationManager.OpenExeConfiguration(ConfigurationUserLevel.None);
                //if (config.AppSettings.Settings[configName] != null)
                //{
                //    config.AppSettings.Settings.Remove(configName);
                //}
                //config.AppSettings.Settings.Add(configName, configValue);
                //config.Save(ConfigurationSaveMode.Modified, true);
                //ConfigurationManager.RefreshSection("appSettings");

                int uid = 10;
                string name = "emanuel";


                JwtTokenService jwtTokenService = new(configValue);


                string jwt = jwtTokenService.GenerateToken(uid, name, DateTime.UtcNow.AddDays(5));

                int? validatedUid = jwtTokenService.GetUidFromToken(jwt);

                Assert.AreEqual(uid, validatedUid);
            }
            catch (Exception ex) { throw ex; }
        }
    }
}