using System.Diagnostics.CodeAnalysis;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// Raises the number of sounds Unity mixes at once. Unity mixes at most numRealVoices sources (the game ships 64) and
/// silences the rest; big battles exceed that and all sound cuts out. The virtual cap (512) is raised too, since Unity logs a
/// warning for every sound past it. Changing either restarts the audio system, which empties every recording that a plugin
/// has read from a file by then. So this is a plugin of its own: BepInEx starts plugins in the order of their ids, and
/// this id comes before all others. Its DLL is separate too, because NOWT takes the first plugin in TheaterCommand.dll for
/// Theater Command itself.
/// </summary>
[BepInPlugin(PluginInfo.SoundGuid, PluginInfo.Name + " Sound", PluginInfo.Version)]
[BepInIncompatibility(PluginInfo.OriginalGuid)]
[SuppressMessage("Usage", "CA2243:Attribute string literals should parse correctly", Justification = "A BepInEx plugin GUID is a name, not a System.Guid.")]
public sealed class CommanderSoundPlugin : BaseUnityPlugin
{
    private const int MostRealVoices = 255;
    private const int WantedVirtualVoices = 2048;

    private void Awake()
    {
        // Theater Command's own settings, which it writes itself later on. Only read here.
        ConfigFile settings = new(Path.Combine(Paths.ConfigPath, PluginInfo.Guid + ".cfg"), saveOnInit: false) { SaveOnConfigSet = false };
        if (!settings.Bind("General", "Enabled", true).Value)
        {
            return;
        }

        AudioConfiguration audio = AudioSettings.GetConfiguration();
        int wanted = Mathf.Clamp(settings.Bind("General", "RealAudioVoices", MostRealVoices).Value, 1, MostRealVoices);
        if (audio.numRealVoices >= wanted && audio.numVirtualVoices >= WantedVirtualVoices)
        {
            return;
        }

        int was = audio.numRealVoices;
        int wasVirtual = audio.numVirtualVoices;
        audio.numRealVoices = Mathf.Max(audio.numRealVoices, wanted);
        audio.numVirtualVoices = Mathf.Max(audio.numVirtualVoices, WantedVirtualVoices);
        bool reset = AudioSettings.Reset(audio);
        AudioConfiguration now = AudioSettings.GetConfiguration();
        Logger.LogInfo($"Audio voices: {now.numRealVoices} real (was {was}), {now.numVirtualVoices} virtual (was {wasVirtual}), "
            + $"buffer {now.dspBufferSize} samples at {now.sampleRate} Hz{(reset ? string.Empty : ", the audio reset failed")}.");
    }
}
