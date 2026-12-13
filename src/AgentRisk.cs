using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Tyg
{
    // Requests that always need a fresh yes
    static class AgentRisk
    {
        const RegexOptions I = RegexOptions.IgnoreCase;
        // Flags count anywhere in the same command: rm x -rf, rm -f -r x, rd /q /s, git clean -d -f
        static readonly Regex Wipe = new Regex(@"(?<!\bgit\s+)\brm\b[^|;&\n]*\s(-\w*[rR]\w*|--recursive)\b|\bremove-item\b[^|;&\n]*-recurse|\b(rmdir|rd)\b[^|;&\n]*\s/s\b|\bdel\b[^|;&\n]*\s/s\b|\bgit\s+clean\b[^|;&\n]*\s(-\w*f|--force\b)|\bgit\s+reset\s+--hard\b|\bformat(-volume)?\s+[a-z]:|\bdiskpart\b|\bmkfs\b|\bdd\s+if=", I);
        // A download piped into a shell, also through tee or a full path, or fed through $( ), <( ) or backticks
        static readonly Regex FetchRun = new Regex(@"\b(curl|wget|iwr|irm|invoke-webrequest|invoke-restmethod)\b[^;\n]*\|\s*(sudo\s+(-\S+\s+)*)?(env\s+)?([\w.~-]*[\\/])*((sh|bash|zsh|dash|ksh|iex|invoke-expression|pwsh|powershell)(\.exe)?\b|(python3?|node|perl|ruby)(\.exe)?(\s+-)?\s*($|[;&|]))|\b(sh|bash|zsh|dash|ksh|eval|source|iex|invoke-expression|pwsh|powershell)\b[^\n]*(\$\(|<\(|`)\s*(curl|wget|iwr|irm|invoke-webrequest|invoke-restmethod)\b|\biex\s*\(\s*(new-object|iwr|irm|invoke-)|\b(pwsh|powershell)(\.exe)?\b[^|;&\n]*\s-e(nc|ncodedcommand)?\s", I);
        // Secret files, also right after < > ( ) or a backtick: cat .env>x, $(cat .env), cat <.env, tar czf a ~/.ssh
        static readonly Regex SecretPath = new Regex(@"(^|[\\/\s""'=<>()`])(\.env(?!\.(example|sample|template|dist)\b)(\.[\w-]+)?|id_rsa|id_ed25519|id_ecdsa|[\w-]+\.pem|[\w-]+\.key|\.npmrc|\.pypirc|\.netrc|\.git-credentials|credentials\.json|kulia\.session|groq\.key)($|[\s""';|&<>()`])|[\\/]\.(ssh|aws|gnupg)($|[\\/\s""';|&<>()`])", I);
        static readonly Regex ForcePush = new Regex(@"\bgit\s+push\b[^|;&\n]*(--force\b|-f\b|--force-with-lease\b)", I);
        // Files that change what an agent may do, or what runs later: agent settings, git hooks, shell profiles, Tyg's own settings
        static readonly Regex ConfigPath = new Regex(@"[\\/]\.claude[\\/]settings(\.local)?\.json\b|(^|[\\/\s""'=<>])\.claude[\\/]settings(\.local)?\.json\b|\.git[\\/]hooks([\\/]|\b)|(^|[\\/\s""'=<>])\.(bashrc|bash_profile|zshrc|zprofile|profile)\b|\b\w*profile\.ps1\b|[\\/]Tyg[\\/]settings\.ini\b", I);
        // Shell commands that write a file
        static readonly Regex Writes = new Regex(@">|\btee\b|\bsed\b[^|;&\n]*\s-i|\b(cp|mv|ln|chmod|install|copy|move|xcopy|robocopy)\b|\b(set-content|add-content|out-file|copy-item|move-item|new-item|rename-item)\b", I);

        // Short reason, or null when ordinary
        public static string Of(string tool, Dictionary<string, object> input)
        {
            if (input == null) return null;
            if (tool == "Bash" || tool == "PowerShell")
            {
                string cmd = Json.Str(input, "command");
                if (Wipe.IsMatch(cmd)) return Lang.T("hapus massal");
                if (FetchRun.IsMatch(cmd)) return Lang.T("unduh lalu jalankan");
                if (SecretPath.IsMatch(cmd)) return Lang.T("menyentuh rahasia");
                if (ForcePush.IsMatch(cmd)) return Lang.T("push paksa");
                if (ConfigPath.IsMatch(cmd) && Writes.IsMatch(cmd)) return Lang.T("mengubah pengaturan");
                return null;
            }
            string path = Json.Str(input, "file_path");
            if (path.Length > 0 && SecretPath.IsMatch(" " + path + " ")) return tool == "Read" ? Lang.T("membaca rahasia") : Lang.T("menyentuh rahasia");
            if (path.Length > 0 && tool != "Read" && ConfigPath.IsMatch(" " + path + " ")) return Lang.T("mengubah pengaturan");
            return null;
        }
    }
}
