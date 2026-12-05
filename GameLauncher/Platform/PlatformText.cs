namespace GameLauncher.Platform
{
    /// <summary>
    /// The player-facing words that name the operating system or its parts. The Windows ones are word for word what the
    /// Windows launcher has always said.
    /// </summary>
    internal sealed class PlatformText
    {
        public static readonly PlatformText Windows = new PlatformText
        {
            OsName = "Windows",
            Computer = "PC",
            ExeMissingStatus = "Arcana.exe is missing",
            ExeMissingDetail = "Windows Security may have removed it. Click Repair.",
            ExeMissingQuestion = "Arcana.exe is missing from the game folder. Windows Security or another antivirus may have removed it.\n\n" +
                                 "Arcana Launcher will download it again. If it disappears again, allow Arcana in your antivirus, or ask for help at ",
            RemoveLauncherHint = "To remove the launcher too, use Apps in Windows Settings.",
            InstalledCopyHint = "This is another copy. Use the one in the Start menu.",
            InstallOffer = "Its own folder and a Start menu shortcut. Your game comes along.",
        };

        public static readonly PlatformText Mac = new PlatformText
        {
            OsName = "macOS",
            Computer = "Mac",
            ExeMissingStatus = "Arcana is missing",
            ExeMissingDetail = "Something removed it from the game folder. Click Repair.",
            ExeMissingQuestion = "Arcana is missing from the game folder. An antivirus or a cleanup app may have removed it.\n\n" +
                                 "Arcana Launcher will download it again. If it disappears again, ask for help at ",
            RemoveLauncherHint = "To remove the launcher too, move Arcana Launcher from Applications to the Bin.",
            InstalledCopyHint = "This is another copy. Use the one in Applications.",
            InstallOffer = "",
        };

        public static readonly PlatformText Linux = new PlatformText
        {
            OsName = "Linux",
            Computer = "computer",
            ExeMissingStatus = "Arcana is missing",
            ExeMissingDetail = "Something removed it from the game folder. Click Repair.",
            ExeMissingQuestion = "Arcana is missing from the game folder. An antivirus or a cleanup tool may have removed it.\n\n" +
                                 "Arcana Launcher will download it again. If it disappears again, ask for help at ",
            RemoveLauncherHint = "To remove the launcher too, delete the Arcana Launcher folder in ~/.local/share.",
            InstalledCopyHint = "This is another copy. Use the one in your applications menu.",
            InstallOffer = "Its own folder and an applications menu entry. Your game comes along.",
        };

        /// <summary>"Windows", "macOS", "Linux": "{OsName} did not let Arcana Launcher write to ...".</summary>
        public string OsName { get; private set; }
        /// <summary>"PC", "Mac", "computer": "this {Computer}".</summary>
        public string Computer { get; private set; }
        public string ExeMissingStatus { get; private set; }
        public string ExeMissingDetail { get; private set; }
        /// <summary>Asked before a repair after the game's executable vanished; the support address follows.</summary>
        public string ExeMissingQuestion { get; private set; }
        public string RemoveLauncherHint { get; private set; }
        public string InstalledCopyHint { get; private set; }
        public string InstallOffer { get; private set; }
    }
}
