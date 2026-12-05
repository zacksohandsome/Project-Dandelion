using System;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Dandelion.Campaign
{
    public sealed class GameSettingsPanel : MonoBehaviour
    {
        private static readonly Vector2Int[] Sizes =
        {
            new(1280, 720), new(1600, 900), new(1920, 1080), new(2560, 1440), new(3840, 2160)
        };

        private const float ConfirmSeconds = 12f;
        [SerializeField] private Text heading;
        [SerializeField] private Text[] rowLabels;
        [SerializeField] private Text displayMode;
        [SerializeField] private Text resolution;
        [SerializeField] private Text language;
        [SerializeField] private Text countdown;
        [SerializeField] private Text[] volumeValues;
        [SerializeField] private Button modeButton;
        [SerializeField] private Button previousSize;
        [SerializeField] private Button nextSize;
        [SerializeField] private Button languageButton;
        [SerializeField] private Button applyDisplay;
        [SerializeField] private Button acceptDisplay;
        [SerializeField] private Button cancelDisplay;
        [SerializeField] private Button close;
        [SerializeField] private Slider master;
        [SerializeField] private Slider music;
        [SerializeField] private Slider effects;
        [SerializeField] private Toggle muted;
        [SerializeField] private AudioSource audioPreview;
        [SerializeField] private AudioClip effectsPreview;
        [SerializeField] private AudioClip musicPreview;

        private Vector2Int[] sizes;
        private int sizeIndex;
        private bool fullscreen;
        private bool confirming;
        private float confirmUntil;
        private int displayedSeconds;
        private float nextPreview;
        private Vector2Int previousSizeValue;
        private FullScreenMode previousMode;
        private Action finished;

        private void Awake()
        {
            modeButton.onClick.AddListener(() => { fullscreen = !fullscreen; Render(); });
            previousSize.onClick.AddListener(() => SelectSize(-1));
            nextSize.onClick.AddListener(() => SelectSize(1));
            languageButton.onClick.AddListener(GameText.ToggleLanguage);
            applyDisplay.onClick.AddListener(PreviewDisplay);
            acceptDisplay.onClick.AddListener(AcceptDisplay);
            cancelDisplay.onClick.AddListener(RollBackDisplay);
            close.onClick.AddListener(Close);
            master.onValueChanged.AddListener(_ => ChangeVolume(effectsPreview, effects.value));
            music.onValueChanged.AddListener(_ => ChangeVolume(musicPreview, music.value));
            effects.onValueChanged.AddListener(_ => ChangeVolume(effectsPreview, effects.value));
            muted.onValueChanged.AddListener(_ => ChangeVolume(effectsPreview, effects.value));
        }

        private void OnEnable() => GameText.Changed += Render;

        private void OnDisable()
        {
            GameText.Changed -= Render;
            if (confirming)
                GamePreferences.ApplyDisplay(previousSizeValue, previousMode);
            confirming = false;
            PlayerPrefs.Save();
        }

        public void Open(Action closed)
        {
            finished = closed;
            int width = Display.main.systemWidth;
            int height = Display.main.systemHeight;
            sizes = Sizes.Where(size => size.x <= width && size.y <= height).ToArray();
            if (sizes.Length == 0)
                sizes = new[] { Sizes[0] };
            ResetDisplaySelection();
            master.SetValueWithoutNotify(GamePreferences.MasterVolume);
            music.SetValueWithoutNotify(GamePreferences.MusicVolume);
            effects.SetValueWithoutNotify(GamePreferences.EffectsVolume);
            muted.SetIsOnWithoutNotify(GamePreferences.Muted);
            gameObject.SetActive(true);
            Render();
            modeButton.Select();
        }

        private void ResetDisplaySelection()
        {
            Vector2Int saved = GamePreferences.PreferredSize;
            sizeIndex = Array.IndexOf(sizes, saved);
            if (sizeIndex < 0)
                sizeIndex = Array.FindLastIndex(sizes, size => size.x <= saved.x && size.y <= saved.y);
            sizeIndex = Mathf.Max(0, sizeIndex);
            fullscreen = GamePreferences.PreferFullscreen;
        }

        private void SelectSize(int direction)
        {
            sizeIndex = Mathf.Clamp(sizeIndex + direction, 0, sizes.Length - 1);
            Render();
        }

        // 先預覽實際顯示模式，只有倒數內確認才寫入偏好。
        private void PreviewDisplay()
        {
            previousSizeValue = new Vector2Int(Screen.width, Screen.height);
            previousMode = Screen.fullScreenMode;
            confirming = true;
            confirmUntil = Time.unscaledTime + ConfirmSeconds;
            displayedSeconds = -1;
            GamePreferences.ApplyDisplay(sizes[sizeIndex], fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed);
            Render();
            if (acceptDisplay.interactable)
                acceptDisplay.Select();
            else
                cancelDisplay.Select();
        }

        private bool PreviewApplied()
        {
            if (Application.isEditor)
                return true;
            Vector2Int requested = sizes[sizeIndex];
            FullScreenMode mode = fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed;
            return Screen.width == requested.x && Screen.height == requested.y && Screen.fullScreenMode == mode;
        }

        private void AcceptDisplay()
        {
            if (!confirming || !PreviewApplied())
                return;
            GamePreferences.RememberDisplay(sizes[sizeIndex], fullscreen);
            confirming = false;
            Render();
            applyDisplay.Select();
        }

        private void RollBackDisplay()
        {
            if (!confirming)
                return;
            GamePreferences.ApplyDisplay(previousSizeValue, previousMode);
            confirming = false;
            ResetDisplaySelection();
            Render();
            applyDisplay.Select();
        }

        private void Close()
        {
            gameObject.SetActive(false);
            finished?.Invoke();
            finished = null;
        }

        private void Update()
        {
            if (Keyboard.current?.escapeKey.wasPressedThisFrame == true)
            {
                if (confirming)
                    RollBackDisplay();
                else
                    Close();
                return;
            }

            if (!confirming)
                return;
            if (Time.unscaledTime >= confirmUntil)
                RollBackDisplay();
            else
            {
                bool applied = PreviewApplied();
                if (acceptDisplay.interactable != applied)
                {
                    acceptDisplay.interactable = applied;
                    KeepNavigationInsidePanel();
                }
                ShowCountdown();
            }
        }

        private void ChangeVolume(AudioClip preview, float previewVolume)
        {
            GamePreferences.SetVolume(master.value, music.value, effects.value, muted.isOn);
            RenderVolume();
            if (!muted.isOn && audioPreview != null && preview != null && Time.unscaledTime >= nextPreview)
            {
                nextPreview = Time.unscaledTime + .22f;
                audioPreview.PlayOneShot(preview, previewVolume);
            }
        }

        private void RenderVolume()
        {
            volumeValues[0].text = $"{master.value:P0}";
            volumeValues[1].text = $"{music.value:P0}";
            volumeValues[2].text = $"{effects.value:P0}";
        }

        private void ShowCountdown()
        {
            int seconds = Mathf.CeilToInt(confirmUntil - Time.unscaledTime);
            if (seconds == displayedSeconds)
                return;
            displayedSeconds = seconds;
            countdown.text = GameText.Get("settings.countdown", "Keep these display settings? Restoring in {0}s.", seconds);
        }

        private void Render()
        {
            if (sizes == null)
                return;
            heading.text = GameText.Get("settings.title", "Settings");
            rowLabels[0].text = GameText.Get("settings.mode", "Display mode");
            rowLabels[1].text = GameText.Get("settings.resolution", "Resolution");
            rowLabels[2].text = GameText.Get("settings.master", "Master volume");
            rowLabels[3].text = GameText.Get("settings.music", "Music");
            rowLabels[4].text = GameText.Get("settings.effects", "Sound effects");
            rowLabels[5].text = GameText.Get("settings.mute", "Mute");
            rowLabels[6].text = GameText.Get("settings.language", "Language");
            displayMode.text = fullscreen ? GameText.Get("settings.fullscreen", "Borderless fullscreen") :
                GameText.Get("settings.windowed", "Windowed");
            resolution.text = $"{sizes[sizeIndex].x} × {sizes[sizeIndex].y}";
            language.text = GameText.LanguageCode == "zh-Hant" ? "繁體中文" : "English";
            applyDisplay.GetComponentInChildren<Text>().text = GameText.Get("settings.apply", "Apply display");
            acceptDisplay.GetComponentInChildren<Text>().text = GameText.Ui("Confirm");
            cancelDisplay.GetComponentInChildren<Text>().text = GameText.Ui("Cancel");
            close.GetComponentInChildren<Text>().text = GameText.Get("mouse.close", "Close");
            modeButton.interactable = !confirming;
            previousSize.interactable = !confirming && sizeIndex > 0;
            nextSize.interactable = !confirming && sizeIndex < sizes.Length - 1;
            languageButton.interactable = GameText.Ready;
            applyDisplay.gameObject.SetActive(!confirming);
            acceptDisplay.gameObject.SetActive(confirming);
            acceptDisplay.interactable = confirming && PreviewApplied();
            cancelDisplay.gameObject.SetActive(confirming);
            countdown.gameObject.SetActive(confirming);
            if (confirming)
            {
                displayedSeconds = -1;
                ShowCountdown();
            }
            RenderVolume();
            KeepNavigationInsidePanel();
        }

        private void KeepNavigationInsidePanel()
        {
            Selectable[] controls = { modeButton, previousSize, nextSize, master, music, effects, muted,
                languageButton, applyDisplay, acceptDisplay, cancelDisplay, close };
            Selectable[] available = controls.Where(control => control.isActiveAndEnabled && control.interactable).ToArray();
            for (int i = 0; i < available.Length; i++)
            {
                Selectable control = available[i];
                Navigation navigation = control.navigation;
                navigation.mode = Navigation.Mode.Explicit;
                navigation.selectOnUp = available[(i + available.Length - 1) % available.Length];
                navigation.selectOnDown = available[(i + 1) % available.Length];
                navigation.selectOnLeft = control == nextSize && previousSize.interactable ? previousSize : null;
                navigation.selectOnRight = control == previousSize && nextSize.interactable ? nextSize : null;
                control.navigation = navigation;
            }
        }
    }
}
