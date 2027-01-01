using System.Collections.Generic;
using Osuld;
using osum.AssetManager;
using osum.Graphics;
using osum.UI;
using SkiaSharp;

namespace osum.GameModes.MainMenu;

// The stock ribbons use perspective lettering baked at twice the sprite
// resolution. Keep that density and let the existing menu animate each sprite.
internal static class MainMenuArt
{
    private static readonly Dictionary<string, pTexture> labels = new();
    private static bool Russian => GameHost.Language.TwoLetterISOLanguageName == "ru";
    internal static string NewsTitle => Russian ? "Новости" : "News";

    internal static pTexture Account() => Label(Russian ? "account-ru" : "account-en");
    internal static pTexture Multiplayer() => Label(Russian ? "multiplayer-ru" : "multiplayer-en");
    internal static pTexture Play() => Russian ? Label("play-ru") : TextureManager.Load(OsuTexture.menu_play);
    internal static pTexture Options() => Russian ? Label("options-ru") : TextureManager.Load(OsuTexture.menu_options);
    internal static pTexture News() => Russian ? Label("news-ru") : TextureManager.Load(OsuTexture.news_button);

    private static pTexture Label(string name)
    {
        if (labels.TryGetValue(name, out var texture)) return texture;
        using var stream = NativeAssetManager.Instance.GetFileStream($"MainMenuArt/{name}.png");
        return labels[name] = pTexture.FromImage(SKImage.FromEncodedData(stream), .5f);
    }

    internal static void ShowComingSoon(bool account)
    {
        if (GameBase.ActiveNotification != null) return;
        string title = account ? SongLibrary.T("Account", "Аккаунт") : SongLibrary.T("Multiplayer", "Сетевая игра");
        string message = account
            ? SongLibrary.T("You’ll be able to sign in and manage your profile in a future update.",
                "Вход в аккаунт и настройка профиля появятся в одном из следующих обновлений.")
            : SongLibrary.T("You’ll be able to play with friends online in a future update.",
                "Играть с друзьями по сети можно будет в одном из следующих обновлений.");
        GameBase.Notify(new Notification(title, message, NotificationStyle.Okay));
    }
}
