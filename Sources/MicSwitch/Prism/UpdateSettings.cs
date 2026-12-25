using PoeShared.Squirrel.Updater;

namespace MicSwitch.Prism
{
    internal sealed class UpdateSettings
    {
        public static readonly UpdateSourceInfo[] WellKnownUpdateSources =
        {
            new UpdateSourceInfo
            {
                Uris = new[]
                {
                    @"https://github.com/MythicalAura/MicSwitch-Revamped"
                },
                Id = "Github",
                Name = "GitHub"
            }
        };
    }
}