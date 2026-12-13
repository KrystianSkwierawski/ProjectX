using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Assets.Scripts.Areas.Shared.Subscriptions;
using Assets.Scripts.Areas.Character;
using Assets.Scripts.Areas.Inventory.UI;
using TMPro;

namespace Assets.Scripts.Areas.Shared.UI
{
    public class HoverUI : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        private const float _previewMargin = 8f;

        [SerializeField] private bool _useTooltipLayer;

        private bool _directPreview;
        private string _key;
        private RectTransform _preview;
        private Vector2 _previewDefaultAnchoredPosition;
        private Transform _previewParent;
        private Canvas _previewCanvas;
        private bool _previewOverridesSorting;
        private TMP_Text[] _previewTexts;
        private float[] _previewFontSizes;
        private float[] _previewFontMinimums;
        private float[] _previewFontMaximums;
        private float _previewWidth;

        internal void UseDirectTooltip()
        {
            _useTooltipLayer = true;
            _directPreview = true;
        }

        internal void HideDirectPreview()
        {
            if (_directPreview && _preview != null)
            {
                _preview.gameObject.SetActive(false);
            }
        }

        public void Start()
        {
            _key = gameObject.GetInstanceID().ToString();
            _preview = transform.Find("Preview") as RectTransform;

            if (_preview != null)
            {
                _previewDefaultAnchoredPosition = _preview.anchoredPosition;
                _previewParent = _preview.parent;
                _previewCanvas = _preview.GetComponent<Canvas>();
                _previewOverridesSorting = _previewCanvas != null && _previewCanvas.overrideSorting;
                _previewWidth = _preview.rect.width;
                _previewTexts = _preview.GetComponentsInChildren<TMP_Text>(true);
                _previewFontSizes = new float[_previewTexts.Length];
                _previewFontMinimums = new float[_previewTexts.Length];
                _previewFontMaximums = new float[_previewTexts.Length];

                for (var i = 0; i < _previewTexts.Length; i++)
                {
                    _previewFontSizes[i] = _previewTexts[i].fontSize;
                    _previewFontMinimums[i] = _previewTexts[i].fontSizeMin;
                    _previewFontMaximums[i] = _previewTexts[i].fontSizeMax;
                }
            }
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (gameObject.TryGetComponent<Button>(out var button) && !button.interactable)
            {
                return;
            }

            CursorUI.Instance?.ShowPointer();

            RestorePreviewParent();

            if (_directPreview && _preview != null)
            {
                _preview.gameObject.SetActive(true);
            }
            else
            {
                OnPointerEnterSubscription.Instance.Invoke(_key, new OnPointerEnterEvent());
            }

            ApplyPreviewTextScale();
            ClampPreviewToCanvas(resetPosition: true);

            if (_useTooltipLayer && _preview != null && _preview.gameObject.activeInHierarchy && TooltipLayerUI.Instance != null)
            {
                _preview.SetParent(TooltipLayerUI.Instance.transform, worldPositionStays: true);

                if (_previewCanvas != null)
                {
                    _previewCanvas.overrideSorting = false;
                }
            }
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            CursorUI.Instance?.ShowDefault();

            if (_directPreview)
            {
                HideDirectPreview();
            }
            else
            {
                OnPointerExitSubscription.Instance.Invoke(_key, new OnPointerExitSubscriptionEvent());
            }

            RestorePreviewParent();
        }

        public void OnDisable()
        {
            CursorUI.Instance?.ShowDefault();

            if (_directPreview)
            {
                HideDirectPreview();
            }
            else
            {
                OnPointerExitSubscription.Instance.Invoke(_key, new OnPointerExitSubscriptionEvent());
            }

            // Unity cannot reparent children while their owner is being deactivated.
            // The next pointer enter restores the hierarchy before showing the preview.
        }

        private void OnDestroy()
        {
            if (_useTooltipLayer && _preview != null && _preview.parent != _previewParent)
            {
                Destroy(_preview.gameObject);
            }
        }

        private void RestorePreviewParent()
        {
            if (_preview == null || _previewParent == null || _preview.parent == _previewParent)
            {
                return;
            }

            _preview.SetParent(_previewParent, worldPositionStays: true);
            _preview.anchoredPosition = _previewDefaultAnchoredPosition;

            if (_previewCanvas != null)
            {
                _previewCanvas.overrideSorting = _previewOverridesSorting;
            }
        }

        private void ApplyPreviewTextScale()
        {
            if (_preview == null || _previewTexts == null)
            {
                return;
            }

            var scale = CharacterSettingsManager.Instance.Preferences.TextScalePercent / 100f;
            var canvas = _preview.GetComponentInParent<Canvas>()?.rootCanvas;
            var comparison = _preview.GetComponent<ItemComparisonUI>();

            if (comparison == null && canvas != null && canvas.transform is RectTransform canvasRect)
            {
                var width = Mathf.Min(_previewWidth, Mathf.Max(1f, canvasRect.rect.width - 2 * _previewMargin));
                _preview.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
            }

            for (var i = 0; i < _previewTexts.Length; i++)
            {
                var text = _previewTexts[i];
                text.fontSize = _previewFontSizes[i] * scale;
                text.fontSizeMin = _previewFontMinimums[i] * scale;
                text.fontSizeMax = _previewFontMaximums[i] * scale;
                text.textWrappingMode = TextWrappingModes.Normal;
            }

            comparison?.RefreshTextScale();
        }

        public void ClampPreviewToCanvas(bool resetPosition = false)
        {
            if (_preview == null || !_preview.gameObject.activeInHierarchy)
            {
                return;
            }

            if (resetPosition)
            {
                _preview.anchoredPosition = _previewDefaultAnchoredPosition;
            }

            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(_preview);
            Canvas.ForceUpdateCanvases();

            var rootCanvas = _preview.GetComponentInParent<Canvas>()?.rootCanvas;

            if (rootCanvas == null || rootCanvas.transform is not RectTransform canvasRect || _preview.parent is not RectTransform parentRect)
            {
                return;
            }

            var bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(canvasRect, _preview);
            var safeRect = canvasRect.rect;
            var correction = Vector2.zero;
            var minimumX = safeRect.xMin + _previewMargin;
            var maximumX = safeRect.xMax - _previewMargin;
            var minimumY = safeRect.yMin + _previewMargin;
            var maximumY = safeRect.yMax - _previewMargin;

            correction.x = CalculateCorrection(bounds.min.x, bounds.max.x, minimumX, maximumX);
            correction.y = CalculateCorrection(bounds.min.y, bounds.max.y, minimumY, maximumY);

            if (correction.sqrMagnitude <= 0f)
            {
                return;
            }

            var worldCorrection = canvasRect.TransformVector(new Vector3(correction.x, correction.y, 0f));
            var parentCorrection = parentRect.InverseTransformVector(worldCorrection);
            _preview.anchoredPosition += new Vector2(parentCorrection.x, parentCorrection.y);
        }

        private static float CalculateCorrection(float contentMinimum, float contentMaximum, float safeMinimum, float safeMaximum)
        {
            if (contentMaximum - contentMinimum > safeMaximum - safeMinimum)
            {
                return (safeMinimum + safeMaximum - contentMinimum - contentMaximum) * 0.5f;
            }

            if (contentMinimum < safeMinimum)
            {
                return safeMinimum - contentMinimum;
            }

            return contentMaximum > safeMaximum ? safeMaximum - contentMaximum : 0f;
        }
    }
}
