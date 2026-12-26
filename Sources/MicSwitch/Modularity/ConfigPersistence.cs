using System;
using Newtonsoft.Json;
using PoeShared.Logging;
using PoeShared.Modularity;

namespace MicSwitch.Modularity
{
    /// <summary>
    ///     Shared config-save behavior: the throttling interval every config-save pipeline debounces
    ///     with, and the equality guard that makes a save a no-op when the values were applied from the
    ///     config itself. A reload (device switch, config change) writes the config's values into the UI;
    ///     the throttled save pipelines fire after the reload finished, so without this guard every
    ///     reload would rewrite the file and cascade the config-change events again.
    /// </summary>
    internal static class ConfigPersistence
    {
        /// <summary>
        ///     The save pipelines debounce UI edits with this interval before persisting; one shared
        ///     value keeps every pipeline (main window, microphone controller, overlay) in sync
        /// </summary>
        public static readonly TimeSpan ThrottlingTimeout = TimeSpan.FromMilliseconds(250);

        /// <summary>
        ///     Saves the config only when its serialized form differs from the provider's current one.
        ///     Returns whether the save happened so callers can log the outcome.
        /// </summary>
        public static bool SaveIfChanged<TConfig>(
            IConfigProvider<TConfig> configProvider,
            TConfig config,
            IFluentLog log,
            string description)
            where TConfig : IPoeEyeConfig
        {
            if (JsonConvert.SerializeObject(config) == JsonConvert.SerializeObject(configProvider.ActualConfig))
            {
                log.Debug($"{description} are unchanged, skipping save");
                return false;
            }

            configProvider.Save(config);
            return true;
        }
    }
}
