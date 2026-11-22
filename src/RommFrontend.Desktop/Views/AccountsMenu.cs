using RommFrontend.Core;
using RommFrontend.Core.Storage;
using RommFrontend.Desktop.Ui;

namespace RommFrontend.Desktop.Views;

/// <summary>The list of accounts (users on RomM servers) on this computer: switch to one, add one, remove one.</summary>
internal sealed class AccountsMenu(AppServices services, MainWindow host)
{
    internal static string PictureFor(AppServices services, AccountEntry account) =>
        services.Accounts.PathsFor(account).AvatarFile;

    private const int Attempts = 3;

    /// <summary>
    /// Asks for the account's own password (or API token), so that someone else using this computer can't remove another person's
    /// account. Empty text (closing the keyboard) cancels. Returns true when it was right, or when nothing is saved to check against.
    /// </summary>
    private async Task<bool> ProveOwnerAsync(AccountEntry account)
    {
        (bool canCheck, bool isToken) = services.AccountSecretInfo(account);
        if (!canCheck) return true;
        string what = isToken ? "API token" : "password";

        for (int attempt = 1; attempt <= Attempts; attempt++)
        {
            KeyboardResult typed = await host.ShowKeyboardAsync(new KeyboardOptions { Title = $"{account.Label}'s {what}, to remove the account", Masked = true });
            if (typed.Text.Length == 0) return false;
            if (services.OwnerProved(account, typed.Text)) return true;

            if (attempt == Attempts)
            {
                await host.ChoiceAsync("Not removed", $"That isn't the {what} for {account.Label}, so the account was not removed. Only its owner can remove it.", "OK");
                return false;
            }
            int again = await host.ChoiceAsync("Wrong " + what, $"That isn't the {what} for {account.Label}. Only the account's owner can remove it.", 0, ["Try again", "Cancel"]);
            if (again != 0) return false;
        }
        return false;
    }

    public async Task ShowAsync()
    {
        while (true)
        {
            IReadOnlyList<AccountEntry> accounts = services.Accounts.Accounts;
            List<MenuEntry> entries = accounts.Select(a => new MenuEntry("user", a.Label, a.Host + (a.Id == services.ActiveAccount?.Id ? " · signed in" : ""),
                Leading: new AvatarView(a.Label, a.HasAvatar ? PictureFor(services, a) : null, 30))).ToList();
            entries.Add(new MenuEntry("plus", "Add account", "Another user or another server"));

            int pick = await host.ShowMenuAsync("Accounts", entries,
                "Each account has its own library, play history, saved progress and settings. Games already downloaded from a server are shared by its accounts.");
            if (pick < 0) return;

            if (pick == accounts.Count)
            {
                host.Navigate(new SetupView(services, host, addAccount: true));
                return;
            }

            AccountEntry account = accounts[pick];
            bool current = account.Id == services.ActiveAccount?.Id;
            string[] options = current ? new[] { "Remove", "Cancel" } : new[] { "Switch to", "Remove", "Cancel" };
            int what = await host.ChoiceAsync(account.Label, $"{account.Label} on {account.Host}" + (current ? " (signed in now)" : ""), options.Length - 1, options);
            if (what < 0 || options[what] == "Cancel") continue;

            if (options[what] == "Switch to")
            {
                host.SwitchAccount(account.Id);
                return;
            }

            if (!await ProveOwnerAsync(account)) continue;   // only the account's owner may remove it

            int sure = await host.ChoiceAsync("Remove this account?",
                $"This removes {account.Label} on {account.Host} from this computer, together with the progress and settings saved here for it. " +
                "Your RomM server is not changed, and downloaded games are kept.", 1, ["Remove", "Cancel"]);
            if (sure != 0) continue;

            services.RemoveAccount(account.Id);
            if (current)
            {
                // Whoever is left gets to choose (or the first-run screen when nobody is).
                if (services.Accounts.Accounts.Count > 0) host.AskWhoIsPlayingAgain(); else host.SwitchAccount(null);
                return;
            }
        }
    }
}
