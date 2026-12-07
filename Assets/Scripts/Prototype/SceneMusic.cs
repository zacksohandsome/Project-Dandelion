using UnityEngine;

namespace Dandelion
{
    [RequireComponent(typeof(AudioSource))]
    public sealed class SceneMusic : MonoBehaviour
    {
        [SerializeField] private AudioSource source;
        [SerializeField, Range(0f, 1f)] private float baseVolume = 0.35f;

        // 進入場景時啟用循環音樂，並由 GamePreferences.SetVolume 即時套用音樂音量。
        private void OnEnable()
        {
            GamePreferences.MusicVolumeChanged += ApplyVolume;
            Play(source.clip);
        }

        private void OnDisable()
        {
            GamePreferences.MusicVolumeChanged -= ApplyVolume;
            source.Stop();
        }

        // 遠征由 ExpeditionController.EnterBoard 傳入貨區曲目，同一首已在播放時保留進度。
        public void Play(AudioClip clip)
        {
            if (source.clip != clip)
            {
                source.Stop();
                source.clip = clip;
            }

            ApplyVolume(GamePreferences.MusicVolume);
            if (clip != null && isActiveAndEnabled && !source.isPlaying)
                source.Play();
        }

        private void ApplyVolume(float volume) => source.volume = baseVolume * volume;
    }
}
