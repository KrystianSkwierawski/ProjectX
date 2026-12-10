using Assets.Scripts.Areas.Character;
using TMPro;
using UnityEngine;
using Assets.Scripts.Areas.Shared.Enums;
using Assets.Scripts.Areas.Shared.Mono;

namespace Assets.Scripts.Areas.Shared.UI
{
    public class TranslateUI : MonoBehaviour
    {
        [SerializeField]
        private TranslateKeyEnum _key;

        private TextMeshProUGUI _text;
        private LanguageEnum _language;

        internal void SetKey(TranslateKeyEnum key)
        {
            _key = key;
            Refresh();
        }

        private void OnEnable()
        {
            UserManager.Instance.LanguageChanged += Refresh;

            if (_text != null && _language != UserManager.Instance.Language)
            {
                Refresh();
            }
        }

        private void Start()
        {
            _text = GetComponent<TextMeshProUGUI>();
            Refresh();
        }

        private void OnDisable()
        {
            UserManager.Instance.LanguageChanged -= Refresh;
        }

        private void Refresh()
        {
            if (_text == null)
            {
                return;
            }

            _language = UserManager.Instance.Language;
            _text.text = TranslateManager.Instance.GetByKey(_key);
        }
    }
}
