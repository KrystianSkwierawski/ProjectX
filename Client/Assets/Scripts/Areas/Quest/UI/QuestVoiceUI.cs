using System;
using System.Collections.Generic;
using Assets.Scripts.Areas.Character;
using Assets.Scripts.Areas.Quest.Enums;
using Assets.Scripts.Areas.Quest.Models;
using Assets.Scripts.Areas.Shared.Enums;
using Assets.Scripts.Areas.Shared.Mono;
using Assets.Scripts.Areas.Shared.UI;
using Newtonsoft.Json;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Assets.Scripts.Areas.Quest.UI
{
    public sealed class QuestVoiceUI : MonoBehaviour
    {
        private readonly Queue<(QuestEnum QuestId, LanguageEnum TextLanguage, bool TurnIn, string Title, string Text)> _pending = new();
        private readonly List<(RectTransform Rect, Canvas Canvas)> _hudPanels = new();
        private readonly Vector3[] _corners = new Vector3[4];
        private AudioSource _source;
        private Canvas _canvas;
        private RectTransform _panel;
        private RectTransform _actionBars;
        private RectTransform _castBar;
        private TMP_Text _title;
        private TMP_Text _description;
        private TextOverflowModes _descriptionOverflowMode;
        private TMP_Text _pauseLabel;
        private Vector2 _panelSize;
        private Vector2 _panelInset;
        private SubtitleTiming _timing;
        private double _subtitleSampleCount;
        private int _pageIndex;
        private bool _paused;

        internal bool IsOpen => _panel != null && _panel.gameObject.activeInHierarchy;

        internal void Bind(RectTransform panel)
        {
            _canvas = GetComponent<Canvas>();
            _panel = panel;
            _panelSize = panel.sizeDelta;
            _panelInset = panel.anchoredPosition;
            _title = panel.Find("Title").GetComponent<TMP_Text>();
            _description = panel.Find("Description").GetComponent<TMP_Text>();
            _descriptionOverflowMode = _description.overflowMode;

            var pause = panel.Find("Pause").GetComponent<Button>();
            var close = panel.Find("Close").GetComponent<Button>();

            _pauseLabel = pause.transform.Find("Text").GetComponent<TMP_Text>();
            pause.onClick.AddListener(TogglePause);
            close.onClick.AddListener(Skip);

            _source = gameObject.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.spatialBlend = 0f;

            var settings = CharacterSettingsManager.Instance;
            SetVolume(settings.Preferences.VoiceVolume);
            settings.VoiceVolumeChanged += SetVolume;

            TrackHudPanel(transform.Find("DamageMeter"));

            foreach (var root in gameObject.scene.GetRootGameObjects())
            {
                if (root.name == "ChatCanvas")
                {
                    TrackHudPanel(root.transform.Find("Container"));
                }
                else if (root.name == "InventoryCanvas")
                {
                    TrackHudPanel(root.transform.Find("Inventory"));
                    TrackHudPanel(root.transform.Find("Loot"));
                }
                else if (root.name == "ActionBarsCanvas")
                {
                    _actionBars = root.transform.Find("ActionBars") as RectTransform;
                }
                else if (root.name == "ProgressBarCanvas")
                {
                    _castBar = root.transform.Find("ProgressBarBorder") as RectTransform;
                }
            }
        }

        private void TrackHudPanel(Transform panel)
        {
            if (panel is RectTransform rect)
            {
                _hudPanels.Add((rect, rect.GetComponentInParent<Canvas>(true)));
            }
        }

        internal void Enqueue(QuestDto quest, bool turnIn)
        {
            var language = QuestManager.Instance.DefinitionLanguage;
            var text = turnIn ? quest.CompleteDescription : quest.Description;

            if (string.IsNullOrWhiteSpace(text))
            {
                Debug.LogWarning($"[QuestVoiceUI] Missing text for {quest.Id}, language={language}, turnIn={turnIn}.", this);

                return;
            }

            _pending.Enqueue((quest.Id, language, turnIn, quest.Title, text));
            Debug.Log($"[QuestVoiceUI] Queued {quest.Id}, textLanguage={language}, turnIn={turnIn}, pending={_pending.Count}.", this);

            if (_source.clip == null)
            {
                PlayNext();
            }
        }

        internal void Clear()
        {
            _pending.Clear();

            if (_source != null)
            {
                PlayNext();
            }
        }

        private void OnDisable() => Clear();

        private void OnDestroy() => CharacterSettingsManager.Instance.VoiceVolumeChanged -= SetVolume;

        private void SetVolume(int volume) => _source.volume = volume / 100f;

        private void Update()
        {
            if (_paused || _source == null || _source.clip == null || AudioListener.pause)
            {
                return;
            }

            if (!_source.isPlaying)
            {
                PlayNext();
            }
            else
            {
                UpdatePage();
            }
        }

        private void LateUpdate()
        {
            if (_panel != null && _panel.gameObject.activeSelf)
            {
                RefreshLayout();
            }
        }

        private void PlayNext()
        {
            _source.Stop();
            _source.clip = null;
            _timing = null;
            _paused = false;

            while (_pending.Count > 0)
            {
                var line = _pending.Dequeue();
                var stage = line.TurnIn ? "complete" : "offer";
                var voiceLanguage = CharacterSettingsManager.Instance.NarrationLanguage;
                var path = $"QuestVoice/{voiceLanguage}/{(short)line.QuestId}-{stage}";
                var clip = Resources.Load<AudioClip>(path);

                if (clip == null)
                {
                    Debug.LogWarning($"[QuestVoiceUI] Missing recording at {path}.", this);

                    continue;
                }

                var subtitlePath = $"QuestVoice/{line.TextLanguage}/{(short)line.QuestId}-{stage}";
                var subtitleClip = line.TextLanguage == voiceLanguage ? clip : Resources.Load<AudioClip>(subtitlePath);
                _timing = subtitleClip == null ? null : LoadTiming(subtitlePath, subtitleClip, line.Text);

                if (_timing == null)
                {
                    Debug.LogWarning($"[QuestVoiceUI] Missing or mismatched subtitle timing for {subtitlePath}. Showing paginated quest text.", this);
                }
                else
                {
                    // Track the equivalent playback position in the subtitle recording.
                    _subtitleSampleCount = (double)subtitleClip.samples * _timing.SampleRate / subtitleClip.frequency;
                }

                _source.clip = clip;
                _title.text = line.Title;
                _pageIndex = 0;
                _description.overflowMode = _timing == null ? TextOverflowModes.Page : _descriptionOverflowMode;
                _description.pageToDisplay = 1;
                _description.text = _timing?.Pages[0].Text ?? line.Text;
                UpdatePauseLabel();

                _panel.gameObject.SetActive(true);
                RefreshLayout();

                _source.Play();
                Debug.Log($"[QuestVoiceUI] Playing {line.QuestId}, voiceLanguage={voiceLanguage}, textLanguage={line.TextLanguage}, stage={stage}, pending={_pending.Count}.", this);

                return;
            }

            if (_panel != null)
            {
                _panel.gameObject.SetActive(false);
            }
        }

        private static SubtitleTiming LoadTiming(string path, AudioClip clip, string text)
        {
            var asset = Resources.Load<TextAsset>($"{path}-timing");

            if (asset == null)
            {
                return null;
            }

            SubtitleTiming timing;

            try
            {
                timing = JsonConvert.DeserializeObject<SubtitleTiming>(asset.text);
            }
            catch (JsonException)
            {
                return null;
            }

            if (timing?.Pages == null || timing.Pages.Length == 0
                || !string.Equals(timing.Text, text, StringComparison.Ordinal) || timing.SampleRate <= 0)
            {
                return null;
            }

            var previous = -1;
            var duration = (long)clip.samples * timing.SampleRate / clip.frequency;

            foreach (var page in timing.Pages)
            {
                if (page == null || page.StartSample <= previous || page.StartSample >= duration || string.IsNullOrWhiteSpace(page.Text))
                {
                    return null;
                }

                previous = page.StartSample;
            }

            return timing.Pages[0].StartSample == 0 ? timing : null;
        }

        private void UpdatePage()
        {
            var playbackSample = _source.timeSamples;
            var clipSamples = _source.clip.samples;

            if (_timing == null)
            {
                var pageCount = Mathf.Max(1, _description.textInfo.pageCount);
                var page = 1 + (int)Math.Min(pageCount - 1, (long)playbackSample * pageCount / clipSamples);

                if (_description.pageToDisplay != page)
                {
                    _description.pageToDisplay = page;
                }

                return;
            }

            var sample = playbackSample * _subtitleSampleCount / clipSamples;
            var pageIndex = _timing.Pages.Length - 1;

            while (_timing.Pages[pageIndex].StartSample > sample)
            {
                pageIndex--;
            }

            if (pageIndex != _pageIndex)
            {
                _pageIndex = pageIndex;
                _description.text = _timing.Pages[pageIndex].Text;
            }
        }

        private void TogglePause()
        {
            if (_paused)
            {
                _source.UnPause();
            }
            else
            {
                _source.Pause();
            }

            _paused = !_paused;
            UpdatePauseLabel();
        }

        internal void Skip()
        {
            Debug.Log($"[QuestVoiceUI] Skipped {_source.clip?.name}, pending={_pending.Count}.", this);
            PlayNext();
        }

        private void UpdatePauseLabel()
        {
            var key = _paused ? TranslateKeyEnum.QuestVoiceResume : TranslateKeyEnum.QuestVoicePause;

            _pauseLabel.text = TranslateManager.Instance.GetByKey(key);
        }

        private void RefreshLayout()
        {
            const float margin = 16f;
            const float gap = 8f;
            const float minimumPanelWidth = 320f;
            const float minimumScreenScale = 0.875f;

            var canvasRect = (RectTransform)transform;
            var bounds = canvasRect.rect;
            var bottom = bounds.yMin + _panelInset.y;
            var camera = _canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : _canvas.worldCamera;

            if (_actionBars != null && _actionBars.gameObject.activeInHierarchy)
            {
                GetBounds(_actionBars, _actionBars.GetComponentInParent<Canvas>(), canvasRect, camera, out _, out var actionBarsMax);

                // Reserve the cast bar's row while hidden so narration stays steady during a cast.
                var castSpace = _castBar != null ? ActionBarsUI.CastBarGap + _castBar.rect.height : 0f;
                bottom = Mathf.Max(bottom, actionBarsMax.y + castSpace + gap);
            }

            if (_castBar != null && _castBar.gameObject.activeInHierarchy)
            {
                GetBounds(_castBar, _castBar.GetComponentInParent<Canvas>(), canvasRect, camera, out _, out var castBarMax);
                bottom = Mathf.Max(bottom, castBarMax.y + gap);
            }

            var stackBottom = bottom;

            // Keep the authored 16-unit subtitle near 14 pixels or larger when the canvas shrinks.
            // Scale the entire panel so spacing and controls stay proportional to the text.
            var maxScale = Mathf.Min(bounds.width / (minimumPanelWidth + 2f * margin),
                (bounds.yMax - stackBottom) / (_panelSize.y + margin));
            var panelScale = Mathf.Min(Mathf.Max(1f, minimumScreenScale / _canvas.scaleFactor), Mathf.Max(0.01f, maxScale));
            var scaledMargin = margin * panelScale;
            var width = Mathf.Min(_panelSize.x * panelScale, Mathf.Max(0f, bounds.width - 2f * scaledMargin));
            var height = _panelSize.y * panelScale;
            var right = bounds.center.x + _panelInset.x + width / 2f;

            // A panel can sit above another on narrow screens, so check again after each lift.
            for (var pass = 0; pass < _hudPanels.Count; pass++)
            {
                var previousBottom = bottom;

                foreach (var panel in _hudPanels)
                {
                    if (panel.Rect == null || !panel.Rect.gameObject.activeInHierarchy)
                    {
                        continue;
                    }

                    GetBounds(panel.Rect, panel.Canvas, canvasRect, camera, out var min, out var max);

                    if (min.x < right + gap && max.x > right - width - gap
                        && min.y < bottom + height + gap && max.y + gap > bottom)
                    {
                        bottom = max.y + gap;
                    }
                }

                if (bottom == previousBottom)
                {
                    break;
                }
            }

            bottom = Mathf.Max(stackBottom, Mathf.Min(bottom, bounds.yMax - scaledMargin - height));
            var position = new Vector2(_panelInset.x, bottom - bounds.yMin);
            var size = new Vector2(width / panelScale, _panelSize.y);
            var scale = new Vector3(panelScale, panelScale, 1f);

            if (_panel.sizeDelta != size || _panel.anchoredPosition != position || _panel.localScale != scale)
            {
                _panel.sizeDelta = size;
                _panel.anchoredPosition = position;
                _panel.localScale = scale;
            }
        }

        private void GetBounds(RectTransform panel, Canvas canvas, RectTransform canvasRect, Camera camera, out Vector2 min, out Vector2 max)
        {
            var panelCamera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            panel.GetWorldCorners(_corners);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect,
                RectTransformUtility.WorldToScreenPoint(panelCamera, _corners[0]), camera, out min);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect,
                RectTransformUtility.WorldToScreenPoint(panelCamera, _corners[2]), camera, out max);
        }

        private sealed class SubtitleTiming
        {
            public string Text { get; set; }
            public int SampleRate { get; set; }
            public SubtitlePage[] Pages { get; set; }
        }

        private sealed class SubtitlePage
        {
            public int StartSample { get; set; }
            public string Text { get; set; }
        }
    }
}
