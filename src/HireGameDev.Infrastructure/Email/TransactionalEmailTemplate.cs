namespace HireGameDev.Infrastructure.Email;

/// <summary>
/// Shared, email-client-friendly frame for trusted, already HTML-encoded message markup.
/// Message-specific content, links and plain-text alternatives remain the caller's responsibility.
/// </summary>
internal static class TransactionalEmailTemplate
{
    internal static string Wrap(string content)
    {
        ArgumentNullException.ThrowIfNull(content);
        return $"""
            <table role="presentation" cellpadding="0" cellspacing="0" border="0" width="100%" style="width:100%;border-collapse:collapse;background-color:#f5f4f8;font-family:Arial,Helvetica,sans-serif;color:#25222d;">
              <tr><td align="center" style="padding:28px 12px;">
                <!--[if mso]><table role="presentation" width="560" align="center" cellpadding="0" cellspacing="0" border="0"><tr><td><![endif]-->
                <table role="presentation" cellpadding="0" cellspacing="0" border="0" width="100%" style="width:100%;max-width:560px;border-collapse:separate;background-color:#ffffff;border:1px solid #e5e2eb;border-radius:12px;">
                  <tr><td style="padding:26px 28px 22px;border-bottom:1px solid #eceaf0;">
                    <span style="display:inline-block;color:#24202c;font-size:18px;line-height:24px;font-weight:700;letter-spacing:-0.4px;">HireGameDev<span style="color:#7047c7;">.</span></span>
                  </td></tr>
                  <tr><td style="padding:30px 28px;color:#383442;font-size:15px;line-height:1.65;">
                    {content}
                  </td></tr>
                  <tr><td style="padding:20px 28px;border-top:1px solid #eceaf0;color:#706b79;font-size:12px;line-height:1.6;">
                    <strong style="color:#4b4654;">HireGameDev</strong><br />
                    Connecting the people who make games.
                  </td></tr>
                </table>
                <!--[if mso]></td></tr></table><![endif]-->
              </td></tr>
            </table>
            """;
    }
}
