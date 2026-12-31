using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace DerAgent100.ClaudeChat
{
    static class L
    {
        public static string T(string de, string en) => Settings.German ? de : en;
    }

    /// <summary>Per computer, stored in EditorPrefs, so nothing ends up in the project's repository.</summary>
    static class Settings
    {
        const string Prefix = "DerAgent100.ClaudeChat.";

        public static bool German
        {
            get => EditorPrefs.GetBool(Prefix + "german", Application.systemLanguage == SystemLanguage.German);
            set => EditorPrefs.SetBool(Prefix + "german", value);
        }
        public static string Model
        {
            get => EditorPrefs.GetString(Prefix + "model", "");
            set => EditorPrefs.SetString(Prefix + "model", value);
        }
        public static string Path
        {
            get => EditorPrefs.GetString(Prefix + "path", "");
            set => EditorPrefs.SetString(Prefix + "path", value);
        }
        public static bool UseAccountLogin
        {
            get => EditorPrefs.GetBool(Prefix + "accountLogin", false);
            set => EditorPrefs.SetBool(Prefix + "accountLogin", value);
        }
        public static int FontSize
        {
            get => EditorPrefs.GetInt(Prefix + "fontSize", 12);
            set => EditorPrefs.SetInt(Prefix + "fontSize", value);
        }

        static string TrustKey(string folder) => Prefix + "trusted." + folder.Replace('\\', '/').TrimEnd('/').ToLowerInvariant();
        public static bool IsTrusted(string folder) => EditorPrefs.GetBool(TrustKey(folder), false);
        public static void Trust(string folder) => EditorPrefs.SetBool(TrustKey(folder), true);

        [SettingsProvider]
        static SettingsProvider Provider() => new SettingsProvider("Preferences/Claude Chat", SettingsScope.User)
        {
            label = "Claude Chat",
            activateHandler = (_, root) => Build(root),
            keywords = new[] { "Claude", "Chat" }
        };

        static void Build(VisualElement root)
        {
            root.Clear();
            var page = new VisualElement();
            page.style.paddingLeft = page.style.paddingRight = page.style.paddingTop = 10;
            root.Add(page);

            var language = new PopupField<string>("Sprache / Language", new System.Collections.Generic.List<string> { "Deutsch", "English" }, German ? 0 : 1);
            language.RegisterValueChangedCallback(e => { German = e.newValue == "Deutsch"; Build(root); ClaudeChatWindow.RebuildAll(); });
            page.Add(language);

            var model = new TextField(L.T("Modell (leer = Standard)", "Model (empty = default)")) { value = Model, isDelayed = true };
            model.RegisterValueChangedCallback(e => Model = e.newValue.Trim());
            page.Add(model);

            var login = new PopupField<string>(L.T("Anmeldung", "Sign-in"), new System.Collections.Generic.List<string>
            {
                L.T("Wie Claude Code im Terminal", "Same as Claude Code in the terminal"),
                L.T("claude.ai-Abo (Benutzer-Einstellungen ignorieren)", "claude.ai plan (ignore user settings)")
            }, UseAccountLogin ? 1 : 0);
            login.RegisterValueChangedCallback(_ => UseAccountLogin = login.index == 1);
            page.Add(login);

            var path = new TextField(L.T("Pfad zu claude (leer = automatisch)", "Path to claude (empty = automatic)")) { value = Path, isDelayed = true };
            path.RegisterValueChangedCallback(e => Path = e.newValue.Trim().Trim('"'));
            page.Add(path);

            var size = new SliderInt(L.T("Schriftgröße", "Font size"), 10, 18) { value = FontSize, showInputField = true };
            size.RegisterValueChangedCallback(e => { FontSize = e.newValue; ClaudeChatWindow.RebuildAll(); });
            page.Add(size);

            var result = new Label();
            result.style.whiteSpace = WhiteSpace.Normal;
            page.Add(new Button(() => result.text = ConnectionTest()) { text = L.T("Verbindung testen", "Test connection") });
            page.Add(result);
        }

        /// <summary>Runs "claude auth status"; only the sign-in state is shown, no account data.</summary>
        static string ConnectionTest()
        {
            var executable = ClaudeLocator.Find(Path);
            if (executable == null) return L.T("Claude Code wurde nicht gefunden.", "Claude Code was not found.");
            try
            {
                var info = new System.Diagnostics.ProcessStartInfo(executable, "auth status")
                {
                    UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true
                };
                foreach (var key in System.Linq.Enumerable.ToList(System.Linq.Enumerable.Cast<string>(info.EnvironmentVariables.Keys)))
                    if (Protocol.ShouldRemoveEnv(key, UseAccountLogin)) info.EnvironmentVariables.Remove(key);
                using (var process = System.Diagnostics.Process.Start(info))
                {
                    var output = process.StandardOutput.ReadToEndAsync();
                    if (!process.WaitForExit(15000)) { process.Kill(); return L.T("Zeitüberschreitung.", "Timed out."); }
                    var signedIn = output.Result.Contains("\"loggedIn\": true");
                    return L.T("Claude Code gefunden: ", "Claude Code found: ") + executable + "\n" +
                        (signedIn ? L.T("Angemeldet.", "Signed in.") : L.T("Nicht angemeldet. Bitte im Terminal „claude“ starten und anmelden.", "Not signed in. Please run \"claude\" in a terminal and sign in."));
                }
            }
            catch (System.Exception e) { return e.Message; }
        }
    }
}
