using NamePlaceThing.Match;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NamePlaceThing.UI
{
    /// <summary>Lets the player choose a name, a text face and a head color before entering a room.</summary>
    public sealed class ProfilePage : MonoBehaviour
    {
        private const float SELECTED_SWATCH_SCALE = 1.18f;

        [SerializeField] private AvatarView Preview;
        [SerializeField] private TMP_InputField NameInput;
        [SerializeField] private TMP_InputField FaceInput;
        [SerializeField] private Button[] Swatches;
        [SerializeField] private Button ContinueButton;
        [SerializeField] private Button BackButton;

        private IProfilePageHandler _handler;
        private int _color;

        #region Initialization
        public void Initialize(IProfilePageHandler handler)
        {
            _handler = handler;
            NameInput.characterLimit = PlayerProfileRules.NAME_MAX_LENGTH;
            FaceInput.characterLimit = PlayerProfileRules.FACE_MAX_LENGTH;
            NameInput.onValueChanged.AddListener(_ => RenderPreview());
            FaceInput.onValueChanged.AddListener(_ => RenderPreview());
            for (int i = 0; i < Swatches.Length; i++)
            {
                int color = i;
                Swatches[i].targetGraphic.color = Preview.PaletteColor(color);
                Swatches[i].onClick.AddListener(() => SelectColor(color));
            }
            ContinueButton.onClick.AddListener(Confirm);
            BackButton.onClick.AddListener(() => _handler.OnProfileCancelled());
        }
        #endregion

        #region Page
        public void Show(PlayerProfile profile)
        {
            NameInput.SetTextWithoutNotify(profile.Name ?? string.Empty);
            FaceInput.SetTextWithoutNotify(profile.Face ?? string.Empty);
            _color = profile.Color;
            RenderPreview();
        }

        public void SetAvailable(bool available)
        {
            NameInput.interactable = FaceInput.interactable = available;
            BackButton.interactable = available;
            RenderContinue(available);
        }

        private void SelectColor(int color)
        {
            _color = color;
            RenderPreview();
        }

        private void RenderPreview()
        {
            Preview.Render(FaceInput.text.Trim(), _color);
            for (int i = 0; i < Swatches.Length; i++)
            {
                float scale = i == _color ? SELECTED_SWATCH_SCALE : 1f;
                Swatches[i].transform.localScale = new Vector3(scale, scale, 1f);
                var ring = Swatches[i].transform.Find("Selected");
                if (ring != null) ring.gameObject.SetActive(i == _color);
            }
            RenderContinue(NameInput.interactable);
        }

        private void RenderContinue(bool available)
        {
            ContinueButton.interactable = available && !string.IsNullOrWhiteSpace(NameInput.text);
        }

        private void Confirm()
        {
            if (string.IsNullOrWhiteSpace(NameInput.text)) return;

            var profile = PlayerProfileRules.Sanitize(new PlayerProfile
            {
                Name = NameInput.text,
                Face = FaceInput.text,
                Color = _color
            });
            _handler.OnProfileConfirmed(profile);
        }
        #endregion
    }
}
