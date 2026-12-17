using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Antiforgery;

namespace OurSpace.Identity.Api;

public static class AccountPage
{
    private const string Styles = """
        :root{color-scheme:light;--bg:#f4efe4;--surface:#fffaf1;--surface-2:#f2eadc;--border:#d8cbb6;--text:#253027;--muted:#687160;--accent:#4f7355;--accent-hover:#405f46;--accent-text:#fbf8ef;--secondary:#8b6249;--error-bg:#f9e5de;--error-border:#d29580;--error-text:#8d4532;--notice-bg:#f8efd5;--notice-border:#d6b36c;--notice-text:#75581e;--glow:rgba(168,193,151,.3);--glow-2:rgba(211,186,160,.25);--shadow:0 18px 45px rgba(74,62,42,.1)}
        @media (prefers-color-scheme:dark){:root{color-scheme:dark;--bg:#171a15;--surface:#21271f;--surface-2:#2a3126;--border:#3d4736;--text:#f1ecdf;--muted:#b5b8a7;--accent:#a8c69b;--accent-hover:#bdd7b1;--accent-text:#182114;--secondary:#d1a483;--error-bg:#3a211d;--error-border:#9e5e4c;--error-text:#f0a18c;--notice-bg:#352d1c;--notice-border:#8f7438;--notice-text:#e7c884;--glow:rgba(79,115,85,.2);--glow-2:rgba(139,98,73,.16);--shadow:0 20px 55px rgba(0,0,0,.38)}}
        *{box-sizing:border-box;margin:0;padding:0}
        body{background:radial-gradient(900px 600px at 10% -10%,var(--glow),transparent 62%),radial-gradient(800px 500px at 100% 0%,var(--glow-2),transparent 58%),var(--bg);color:var(--text);font-family:'Inter Variable',Inter,ui-sans-serif,system-ui,-apple-system,BlinkMacSystemFont,'Segoe UI',sans-serif;-webkit-font-smoothing:antialiased;min-height:100vh;display:flex;align-items:center;justify-content:center;padding:24px;line-height:1.55}
        .card{background:var(--surface);border:1px solid var(--border);border-radius:20px;padding:42px 38px;width:100%;max-width:420px;box-shadow:var(--shadow);animation:fadeIn .25s ease}
        @keyframes fadeIn{from{opacity:0;transform:translateY(8px)}to{opacity:1;transform:translateY(0)}}
        .logo{font-size:12px;font-weight:700;color:var(--secondary);letter-spacing:.16em;text-transform:uppercase;margin-bottom:30px;display:block}
        h1{font-family:'Lora Variable',Lora,Georgia,'Times New Roman',serif;font-size:1.8rem;font-weight:600;letter-spacing:-.02em;margin-bottom:8px}
        .sub{font-size:14px;color:var(--muted);margin-bottom:30px;line-height:1.6}
        .notice{background:var(--notice-bg);border:1px solid var(--notice-border);color:var(--notice-text);border-radius:12px;padding:12px 15px;margin-bottom:24px;font-size:13px;line-height:1.5}
        .error{background:var(--error-bg);border:1px solid var(--error-border);color:var(--error-text);border-radius:12px;padding:12px 15px;margin-bottom:24px;font-size:13px;line-height:1.5}
        label{display:block;font-size:12px;font-weight:600;color:var(--muted);letter-spacing:.03em;margin-bottom:7px}
        input{width:100%;background:var(--surface-2);border:1px solid var(--border);color:var(--text);border-radius:11px;padding:11px 14px;font-size:15px;outline:none;margin-bottom:20px;font-family:inherit}
        input:focus{border-color:var(--accent);box-shadow:0 0 0 3px color-mix(in srgb,var(--accent) 22%,transparent)}
        button{width:100%;background:var(--accent);color:var(--accent-text);font-weight:650;font-size:15px;padding:12px;border-radius:11px;border:none;cursor:pointer;margin-top:4px;font-family:inherit;transition:background .15s}
        button:hover{background:var(--accent-hover)}
        .links{margin-top:24px;text-align:center;font-size:13px;color:var(--muted);line-height:2}
        .links a{color:var(--accent);text-decoration:none}
        .links a:hover{text-decoration:underline}
        """;

    public static string Form(HttpContext context, IAntiforgery antiforgery, string title,
        IEnumerable<(string Name, string Type, string Value)> fields,
        string? message = null, bool isError = false,
        string? sub = null, string? linksHtml = null, string submitLabel = "Continue")
    {
        var token = antiforgery.GetAndStoreTokens(context);
        var e = HtmlEncoder.Default;
        var html = new StringBuilder();
        html.Append("<!doctype html><html lang=\"en\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\"><title>")
            .Append(e.Encode(title)).Append(" · OurSpace</title><style>").Append(Styles).Append("</style></head><body><div class=\"card\">");
        html.Append("<span class=\"logo\">✦ OurSpace</span>");
        html.Append("<h1>").Append(e.Encode(title)).Append("</h1>");
        if (sub is not null) html.Append("<p class=\"sub\">").Append(e.Encode(sub)).Append("</p>");
        if (message is not null)
        {
            var cls = isError ? "error" : "notice";
            html.Append("<p role=\"status\" class=\"").Append(cls).Append("\">").Append(e.Encode(message)).Append("</p>");
        }

        html.Append("<form method=\"post\"><input type=\"hidden\" name=\"")
            .Append(e.Encode(token.FormFieldName)).Append("\" value=\"")
            .Append(e.Encode(token.RequestToken ?? string.Empty)).Append("\">");
        foreach (var field in fields)
        {
            if (field.Type == "hidden")
            {
                html.Append("<input type=\"hidden\" name=\"").Append(e.Encode(field.Name))
                    .Append("\" value=\"").Append(e.Encode(field.Value)).Append("\">");
                continue;
            }

            html.Append("<label for=\"f-").Append(e.Encode(field.Name)).Append("\">")
                .Append(e.Encode(field.Name)).Append("</label>")
                .Append("<input id=\"f-").Append(e.Encode(field.Name)).Append("\" name=\"")
                .Append(e.Encode(field.Name)).Append("\" type=\"").Append(e.Encode(field.Type))
                .Append("\" value=\"").Append(e.Encode(field.Value)).Append("\" autocomplete=\"")
                .Append(field.Type == "password" ? "current-password" : "email")
                .Append("\">");
        }

        html.Append("<button type=\"submit\">").Append(e.Encode(submitLabel)).Append("</button></form>");
        if (linksHtml is not null) html.Append("<div class=\"links\">").Append(linksHtml).Append("</div>");
        html.Append("</div></body></html>");
        return html.ToString();
    }

    public static string Info(string title, string? message = null, bool isError = false,
        string? sub = null, string? linksHtml = null)
    {
        var e = HtmlEncoder.Default;
        var html = new StringBuilder();
        html.Append("<!doctype html><html lang=\"en\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\"><title>")
            .Append(e.Encode(title)).Append(" · OurSpace</title><style>").Append(Styles).Append("</style></head><body><div class=\"card\">");
        html.Append("<span class=\"logo\">✦ OurSpace</span>");
        html.Append("<h1>").Append(e.Encode(title)).Append("</h1>");
        if (sub is not null) html.Append("<p class=\"sub\">").Append(e.Encode(sub)).Append("</p>");
        if (message is not null)
        {
            var cls = isError ? "error" : "notice";
            html.Append("<p role=\"status\" class=\"").Append(cls).Append("\">").Append(e.Encode(message)).Append("</p>");
        }
        if (linksHtml is not null) html.Append("<div class=\"links\">").Append(linksHtml).Append("</div>");
        html.Append("</div></body></html>");
        return html.ToString();
    }
}
