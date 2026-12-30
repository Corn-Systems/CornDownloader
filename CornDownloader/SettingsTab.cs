using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Forms;
using CornSystems;   // shared theme, Dpi, DarkTitleBar and CornScrollBar

namespace CornDownloader
{
    // The ⚙ Settings page, opened from the top bar. Changes are saved as soon as they're made.
    internal class settingsTab : listTab
    {
        private readonly appSettings _settings;
        private readonly optionCard _updates, _discord;
        private readonly actionCard _version, _policy;
        private readonly List<Control> _rows;

        public event Action<updateInfo> updateFound;   // so the main form can show its badge

        public settingsTab(appSettings settings) : base("SETTINGS")
        {
            _settings = settings;
            _updates  = optionCard.updates(settings.checkForUpdates);
            _discord  = optionCard.discord(settings.discordRichPresence);
            summary.Text = "Changes are saved as you make them";
            _version = new actionCard(appInfo.name + " v" + appInfo.version, "Checks GitHub once, whether or not the switch above is on.",
                ghost("↺ Check Now", async (s, e) => await checkNowAsync(), theme.textPri),
                ghost("⬇ Releases ↗", (s, e) => proc.open(appInfo.releasesUrl + "/latest"), theme.textPri));
            _policy = new actionCard("Privacy policy", "What the app does and doesn't share.",
                ghost("View", (s, e) => reportDialog.show(FindForm(), "Privacy Policy", "// PRIVACY POLICY", new policyBox(), ("close", "Close", true)), theme.textPri));

            _updates.changed += (s, e) =>
            {
                _settings.checkForUpdates = _updates.isOn;
                settingsManager.save(_settings);
            };
            _discord.changed += (s, e) =>
            {
                _settings.discordRichPresence = _discord.isOn;
                settingsManager.save(_settings);
                discordPresence.apply(_discord.isOn);
            };
            _rows = [groupHeader("Online features"), _updates, _discord, groupHeader("Version"), _version, groupHeader("Privacy"), _policy];
            inner.Controls.AddRange(_rows.ToArray());

            discordPresence.stateChanged += onPresenceChanged;
            showPresence();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) discordPresence.stateChanged -= onPresenceChanged;   // static event: it would keep every rebuilt tab alive
            base.Dispose(disposing);
        }

        public override void activate()
        {
            // The start-up dialog may have changed these since the tab was built
            _updates.isOn = _settings.checkForUpdates;
            _discord.isOn = _settings.discordRichPresence;
            showPresence();
        }

        protected override void reflow()
        {
            if (_rows != null && inner.Width >= 10) uiHelpers.reflowRowsVertically(inner, _rows, 0, 6);
        }

        private void onPresenceChanged()
        {
            try { if (IsHandleCreated) BeginInvoke(new Action(showPresence)); }
            catch (InvalidOperationException ex) { sessionLog.write("SETTINGS", ex); }   // tab disposed in between
        }

        private void showPresence()
        {
            var (text, col) = discordPresence.state switch
            {
                presenceState.notConfigured => ("Not available in this version yet. Your choice is saved.", theme.warning),
                presenceState.waiting       => ("Waiting for the Discord app to open", theme.textDim),
                presenceState.connected     => ("✔ Showing on Discord", theme.success),
                presenceState.rejected      => ("✘ Discord refused the connection. See the session log.", theme.danger),
                _                           => ("", theme.textDim)
            };
            _discord.setNote(text, col);
            reflow();   // the status line changes the card's height
        }

        private async Task checkNowAsync()
        {
            _version.setStatus("⏳ Checking GitHub…", theme.warning);
            _version.Enabled = false;
            var info = await updateChecker.checkAsync();
            if (IsDisposed) return;
            _version.Enabled = true;
            if (info == null) _version.setStatus("✘ Couldn't reach GitHub. Check your connection and try again.", theme.danger);
            else if (info.isNewer)
            {
                _version.setStatus($"⬆ {info.latestTag} is available. You have v{appInfo.version}.", theme.accent);
                updateFound?.Invoke(info);
            }
            else _version.setStatus("✔ You have the latest version", theme.success);
        }
    }
}
