using BepInEx;
using BepInEx.Logging;
using System.Collections.Generic;
using HarmonyLib;
using Rhythm;
using DG.Tweening;
using UnityEngine;
using Arcade.UI.SongSelect;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using System;
using System.Linq;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using BepInEx.Configuration;
using Audio;
using FMODUnity;
using FMOD.Studio;
using FMOD;

namespace UncensoredBookendSetpiece
{
    [BepInPlugin(PLUGIN_GUID, PLUGIN_NAME, PLUGIN_VERSION)]
    [BepInProcess("UNBEATABLE.exe")]
    public class UncensoredBookendSetpiece : BaseUnityPlugin
    {
        public const string PLUGIN_GUID = "com.stefyfresh.UncensoredBookendSetpiece";
        public const string PLUGIN_NAME = "Uncensored Bookend Setpiece";
        public const string PLUGIN_VERSION = "1.0.0";
        internal static new ManualLogSource Logger;

        public static readonly string bookendEventPath = "event:/music/setpiece/C5_setpiece_bookend";
        public static bool loadedBank;
        public static float volume;
        public static bool startedAudio;
        public static Sound sound;
        public static Channel channel;
        public static ChannelGroup musicGroup;

        private void Awake()
        {
            Logger = base.Logger;
            Logger.LogInfo($"Plugin {PLUGIN_GUID} is loaded!");
            var harmony = new Harmony(PLUGIN_GUID);
            harmony.PatchAll();
        }

        public static void LoadBank()
        {
            // Get bank from assembly
            Assembly asm = Assembly.GetExecutingAssembly();
            Stream stream = asm.GetManifestResourceStream(Assembly.GetExecutingAssembly().GetManifestResourceNames()[0]);
            MemoryStream memoryStream = new MemoryStream();
            stream.CopyTo(memoryStream);
            byte[] fileContent = memoryStream.ToArray();
            stream.Dispose();

            // Create textAsset and load bank
            TextAsset bank = new TextAsset(fileContent);
            RuntimeManager.LoadBank(bank, true);

            // Create sound
            RuntimeManager.StudioSystem.getSoundInfo("UncensoredBookend", out SOUND_INFO info);
            RuntimeManager.CoreSystem.createSound(info.name_or_data, info.mode | MODE.CREATESAMPLE | MODE.LOOP_OFF, ref info.exinfo, out sound);

            // Get sub sound
            sound.getNumSubSounds(out int numSubSounds);
            if (numSubSounds > 0)
            {
                sound.getSubSound(0, out sound);
            }

            // Get ChannelGroup
            Bus bus = RuntimeManager.GetBus("bus:/music");
            bus.getChannelGroup(out musicGroup);

            loadedBank = true;
        }
    }



    [HarmonyPatch(typeof(FMODEventController))]
    [HarmonyPatch(nameof(FMODEventController.Update))]
    internal class FMODEventControllerUpdatePatch
    {
        static void Postfix(ref FMODEventController __instance)
        {
            if (!__instance.isMainFMODEventController || !FMODEventController.hasValidEvent) return;

            // Check that this is the bookend setpiece and that it is valid
            if (__instance.PrimaryLayer.ReferencePath == UncensoredBookendSetpiece.bookendEventPath && __instance.instance.Value.isValid())
            {
                // Load bank if not loaded yet
                if (!UncensoredBookendSetpiece.loadedBank) UncensoredBookendSetpiece.LoadBank();

                // If any bank data is loading, do nothing
                if (!RuntimeManager.HaveAllBanksLoaded || RuntimeManager.AnySampleDataLoading()) return;


                EventInstance instance = __instance.instance.Value;

                // Set the volume of the existing instance to 0 so it doesn't play
                if (UncensoredBookendSetpiece.volume == 0) instance.getVolume(out UncensoredBookendSetpiece.volume);
                instance.setVolume(0);

                // Get underlying channel for doing stuff with
                if (instance.getChannelGroup(out ChannelGroup cg) == RESULT.OK)
                {
                    if (cg.getGroup(0, out ChannelGroup subGroup) == RESULT.OK)
                    {
                        if (subGroup.getNumChannels(out int numChan) == RESULT.OK && numChan > 0)
                        {
                            if (subGroup.getChannel(0, out Channel channel) == RESULT.OK)
                            {
                                channel.getPosition(out uint chanPosition, TIMEUNIT.MS);

                                // Start audio if not started
                                if (chanPosition > 0 && !UncensoredBookendSetpiece.startedAudio && UncensoredBookendSetpiece.sound.hasHandle())
                                {
                                    UncensoredBookendSetpiece.Logger.LogInfo(RuntimeManager.CoreSystem.playSound(UncensoredBookendSetpiece.sound, UncensoredBookendSetpiece.musicGroup, false, out Channel customChannel));
                                    UncensoredBookendSetpiece.channel = customChannel;
                                    UncensoredBookendSetpiece.startedAudio = true;
                                }

                                // Sync code (scuffed, but FMOD be FMOD)
                                UncensoredBookendSetpiece.channel.getPosition(out uint chanPositionCustom, TIMEUNIT.MS);
                                int error = (int)chanPosition - (int)chanPositionCustom;
                                // channel.getPitch(out float pitch);

                                if (Mathf.Abs(error) > 125)
                                {
                                    channel.setPitch(1);
                                    // UncensoredBookendSetpiece.Logger.LogWarning("Error is high, seeking!");
                                    UncensoredBookendSetpiece.channel.setPosition(chanPosition, TIMEUNIT.MS);
                                }
                                else
                                {
                                    channel.setPitch(Mathf.Clamp(1 - (error + Time.deltaTime) * 0.005f, 0, 2));
                                }
                                // UncensoredBookendSetpiece.Logger.LogInfo($"Base game: {(int)chanPosition:0} | Custom: {(int)chanPositionCustom:0} | Delta: {error:0} | Pitch: {pitch:0.000}");
                            }
                        }
                    }
                }

                // Set pitch and volume of custom sound to match the required values
                if (UncensoredBookendSetpiece.channel.hasHandle())
                {
                    UncensoredBookendSetpiece.channel.setPitch(Time.timeScale);
                }
            }
        }
    }
}