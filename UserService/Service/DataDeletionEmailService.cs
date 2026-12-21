using BaseModels.Configs;
using System.Net;
using System.Net.Mail;

namespace UserManagementService.Service
{
    public interface IDataDeletionEmailService
    {
        /// <summary>Link para confirmar o pedido de exclusão. Confirmar apaga os dados na hora.</summary>
        Task SendConfirmationAsync(string recipientEmail, string confirmToken, DateTime confirmExpiresAt);
    }

    public class DataDeletionEmailService(SendEmailKeys sendEmailKeys) : IDataDeletionEmailService
    {
        public async Task SendConfirmationAsync(string recipientEmail, string confirmToken, DateTime confirmExpiresAt)
        {
            MailMessage mail = new(sendEmailKeys.senderEmail, recipientEmail)
            {
                Subject = "Confirme a exclusão dos seus dados",
                Body = $"<p>Recebemos um pedido para excluir seus dados. Se foi você, confirme até {confirmExpiresAt:dd/MM/yyyy HH:mm} (UTC). " +
                       "Depois de confirmar, os dados são apagados na hora e isso não pode ser desfeito.</p>" +
                       $"<h2><a href='{sendEmailKeys.url}/User/DataDeletion/Confirm/{confirmToken}'>Revisar e confirmar a exclusão</a></h2>" +
                       "<p>Se não foi você, ignore este email: nada será apagado.</p>",
                IsBodyHtml = true
            };

            using SmtpClient smtpClient = new(sendEmailKeys.host)
            {
                Port = 587,
                EnableSsl = true,
                Credentials = new NetworkCredential(sendEmailKeys.senderEmail, sendEmailKeys.senderPassword)
            };

            await smtpClient.SendMailAsync(mail);
        }
    }
}
