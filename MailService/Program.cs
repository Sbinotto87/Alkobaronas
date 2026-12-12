using System.Net;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

var apiKey = app.Configuration["ApiKey"];
var smtp = app.Configuration.GetSection("Smtp");

// POST /send  { "to": "...", "subject": "...", "message": "...", "link": "..." }
app.MapPost("/send", async (HttpRequest http, SendRequest req) =>
{
    if (http.Headers["X-Api-Key"] != apiKey)
        return Results.Unauthorized();

    if (string.IsNullOrWhiteSpace(req.To) || !MailboxAddress.TryParse(req.To, out var toAddress))
        return Results.BadRequest(new { error = "Invalid 'to' address." });

    var safeMessage = WebUtility.HtmlEncode(req.Message ?? "");
    var safeLink = WebUtility.HtmlEncode(req.Link ?? "");

    var body = new BodyBuilder
    {
        TextBody = $"{req.Message}\n\n{req.Link}",
        HtmlBody = $@"
            <div style=""font-family:Arial,sans-serif;max-width:480px"">
              <h2>Alkobaronas</h2>
              <p>{safeMessage}</p>
              {(string.IsNullOrEmpty(safeLink) ? "" : $@"<p><a href=""{safeLink}""
                 style=""display:inline-block;padding:10px 18px;background:#c0392b;color:#fff;
                         text-decoration:none;border-radius:6px"">Verify email</a></p>
                 <p style=""font-size:12px;color:#777"">Or copy this link:<br>{safeLink}</p>")}
            </div>"
    };

    var mail = new MimeMessage();
    mail.From.Add(new MailboxAddress(smtp["FromName"], smtp["FromAddress"]));
    mail.To.Add(toAddress);
    mail.Subject = req.Subject ?? "Alkobaronas";
    mail.Body = body.ToMessageBody();

    try
    {
        using var client = new SmtpClient();
        await client.ConnectAsync(smtp["Host"], int.Parse(smtp["Port"]!), SecureSocketOptions.StartTlsWhenAvailable);
        if (!string.IsNullOrEmpty(smtp["User"]))
            await client.AuthenticateAsync(smtp["User"], smtp["Password"]);
        await client.SendAsync(mail);
        await client.DisconnectAsync(true);
        return Results.Ok(new { sent = true });
    }
    catch (Exception ex)
    {
        app.Logger.LogError(ex, "Sending mail failed");
        return Results.Problem("Mail sending failed: " + ex.Message, statusCode: 502);
    }
});

app.Run();

record SendRequest(string To, string? Subject, string? Message, string? Link);
