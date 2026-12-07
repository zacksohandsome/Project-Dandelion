using System;
using UnityEngine;

namespace Dandelion
{
    public static class GamePreferences
    {
        private const string MasterKey = "Dandelion.Audio.Master";
        private const string MusicKey = "Dandelion.Audio.Music";
        private const string EffectsKey = "Dandelion.Audio.Effects";
        private const string MuteKey = "Dandelion.Audio.Mute";
        private const string WidthKey = "Dandelion.Display.Width";
        private const string HeightKey = "Dandelion.Display.Height";
        private const string ModeKey = "Dandelion.Display.Mode";

        public static event Action<float> MusicVolumeChanged;

        public static float MasterVolume => Mathf.Clamp01(PlayerPrefs.GetFloat(MasterKey, 1f));
        public static float MusicVolume => Mathf.Clamp01(PlayerPrefs.GetFloat(MusicKey, 1f));
        public static float EffectsVolume => Mathf.Clamp01(PlayerPrefs.GetFloat(EffectsKey, 1f));
        public static bool Muted => PlayerPrefs.GetInt(MuteKey) != 0;

        public static Vector2Int PreferredSize => new(PlayerPrefs.GetInt(WidthKey, Screen.width),
            PlayerPrefs.GetInt(HeightKey, Screen.height));
        public static bool PreferFullscreen => PlayerPrefs.GetInt(ModeKey,
            Screen.fullScreenMode == FullScreenMode.Windowed ? 0 : 1) != 0;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void ApplySaved()
        {
            ApplyMaster();
            if (PlayerPrefs.HasKey(WidthKey))
                ApplyDisplay(PreferredSize, PreferFullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed);
        }

        public static void SetVolume(float master, float music, float effects, bool muted)
        {
            float previousMusic = MusicVolume;
            PlayerPrefs.SetFloat(MasterKey, Mathf.Clamp01(master));
            float musicVolume = Mathf.Clamp01(music);
            PlayerPrefs.SetFloat(MusicKey, musicVolume);
            PlayerPrefs.SetFloat(EffectsKey, Mathf.Clamp01(effects));
            PlayerPrefs.SetInt(MuteKey, muted ? 1 : 0);
            ApplyMaster();
            if (previousMusic != musicVolume)
                MusicVolumeChanged?.Invoke(musicVolume);
        }

        private static void ApplyMaster() => AudioListener.volume = Muted ? 0f : MasterVolume;

        public static void ApplyDisplay(Vector2Int size, FullScreenMode mode)
        {
            if (!Application.isEditor)
                Screen.SetResolution(size.x, size.y, mode);
        }

        public static void RememberDisplay(Vector2Int size, bool fullscreen)
        {
            PlayerPrefs.SetInt(WidthKey, size.x);
            PlayerPrefs.SetInt(HeightKey, size.y);
            PlayerPrefs.SetInt(ModeKey, fullscreen ? 1 : 0);
            PlayerPrefs.Save();
        }
    }
}
