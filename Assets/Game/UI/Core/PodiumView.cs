using System.Collections.Generic;
using System.Text;
using DG.Tweening;
using NamePlaceThing.Scoring;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NamePlaceThing.UI
{
    /// <summary>
    /// Final results podium: the top three places stand on pedestals that rise, their players drop onto them,
    /// and fireworks go off.
    /// </summary>
    internal sealed class PodiumView
    {
        private const int PLACE_COUNT = 3;
        private const int MAX_PER_PLACE = 3;
        private const float PODIUM_HEIGHT = 360f;
        private const float BLOCK_SIDE_PADDING = 4f;
        private const float GAP = 2f;
        private const float POINTS_HEIGHT = 28f;
        private const float NAME_HEIGHT = 26f;
        private const float CROWN_SIZE = 54f;
        private const float SOLO_AVATAR_SIZE = 76f;
        private const float PAIR_AVATAR_SIZE = 52f;
        private const float TRIO_AVATAR_SIZE = 36f;
        private const float AVATAR_SPACING = 1f;
        private const float NAME_MIN_SIZE = 18f;
        private const float NAME_MAX_SIZE = 26f;
        private const float POINTS_MIN_SIZE = 14f;
        private const float POINTS_MAX_SIZE = 26f;
        private const float RANK_SIZE = 48f;
        private const float PEDESTAL_CORNER_SCALE = 4f;

        private const float PLACE_STAGGER_SECONDS = 0.3f;
        private const float RISE_SECONDS = 0.4f;
        private const float DROP_SECONDS = 0.5f;
        private const float DROP_HEIGHT = 120f;
        private const float LABEL_FADE_SECONDS = 0.3f;
        private const float CROWN_SECONDS = 0.35f;
        private const float FIREWORKS_START = 1.3f;

        // Indexed by rank - 1.
        private static readonly float[] BLOCK_HEIGHTS = { 150f, 110f, 80f };
        private static readonly int[] ROCKETS = { 7, 4, 4 };
        private static readonly int[] COLUMN_OF_PLACE = { 1, 0, 2 };
        private static readonly Color[] BLOCK_COLORS =
        {
            new Color32(255, 200, 40, 255),
            new Color32(190, 205, 220, 255),
            new Color32(225, 140, 80, 255)
        };

        private TweenRegistry _tweens;
        private RectTransform _root;
        private readonly FireworksMotion _fireworks = new();
        private readonly Place[] _places = new Place[PLACE_COUNT];
        private string _key;
        private int _seenRound;

        private sealed class Place
        {
            public RectTransform Column;
            public RectTransform Block;
            public RectTransform Avatars;
            public CanvasGroup AvatarsGroup;
            public CanvasGroup LabelsGroup;
            public TMP_Text Points;
            public RectTransform Crown;
            public readonly Person[] People = new Person[MAX_PER_PLACE];
            public int Count;
        }

        private sealed class Person
        {
            public RectTransform Avatar;
            public AvatarView View;
            public TMP_Text Name;
        }

        public bool IsPlaying
        {
            get
            {
                if (_root == null) return false;
                return _tweens.IsPlaying(_root, MotionChannel.Fade) || _fireworks.IsPlaying;
            }
        }

        /// <summary>Builds the hidden podium inside the results content at the given sibling index.</summary>
        public void Initialize(RectTransform content, int siblingIndex, RectTransform avatarTemplate,
            TMP_Text headingStyle, TMP_Text bodyStyle, Sprite pedestalSprite, Sprite crown, Sprite spark,
            RectTransform effectsLayer, TweenRegistry tweens)
        {
            _tweens = tweens;
            if (content == null || avatarTemplate == null || headingStyle == null || bodyStyle == null) return;

            _fireworks.Initialize(effectsLayer, spark, tweens);
            CreateRoot(content, siblingIndex);
            for (int i = 0; i < PLACE_COUNT; i++)
                _places[i] = CreatePlace(i, avatarTemplate, headingStyle, bodyStyle, pedestalSprite, crown);
            _root.gameObject.SetActive(false);
        }

        #region Rendering
        /// <summary>Shows the podium for these standings (best first) and returns the players not placed on it.</summary>
        public List<ScoreRowSnapshot> Render(IReadOnlyList<ScoreRowSnapshot> standings)
        {
            var rest = new List<ScoreRowSnapshot>();
            if (standings == null || standings.Count == 0)
            {
                Hide();
                return rest;
            }

            if (_root == null)
            {
                rest.AddRange(standings);
                return rest;
            }

            var placed = new List<ScoreRowSnapshot>[PLACE_COUNT];
            for (int i = 0; i < PLACE_COUNT; i++)
                placed[i] = new List<ScoreRowSnapshot>();
            SortIntoPlaces(standings, placed, rest);

            string key = KeyOf(standings);
            if (key != _key)
            {
                Complete();
                _key = key;
                for (int i = 0; i < PLACE_COUNT; i++)
                    ShowPlace(_places[i], i, placed[i]);
            }

            _root.gameObject.SetActive(true);
            return rest;
        }

        /// <summary>Hides the podium and stops the show.</summary>
        public void Hide()
        {
            if (_root == null) return;

            Complete();
            _root.gameObject.SetActive(false);
        }

        private static void SortIntoPlaces(IReadOnlyList<ScoreRowSnapshot> standings,
            List<ScoreRowSnapshot>[] placed, List<ScoreRowSnapshot> rest)
        {
            foreach (var score in standings)
            {
                bool onPodium = score.Rank >= 1 && score.Rank <= PLACE_COUNT
                    && placed[score.Rank - 1].Count < MAX_PER_PLACE;
                if (onPodium) placed[score.Rank - 1].Add(score);
                else rest.Add(score);
            }
        }

        private static string KeyOf(IReadOnlyList<ScoreRowSnapshot> standings)
        {
            var key = new StringBuilder();
            foreach (var score in standings)
            {
                key.Append(score.PlayerKey).Append('|').Append(score.Rank).Append('|');
                key.Append(score.TotalPoints).Append('|').Append(score.AvatarFace).Append('|');
                key.Append(score.AvatarColor).Append('|').Append(score.DisplayName).Append('\n');
            }

            return key.ToString();
        }

        private static void ShowPlace(Place place, int index, List<ScoreRowSnapshot> scores)
        {
            place.Count = scores.Count;
            // Columns are anchored, so hiding an empty one does not move the others.
            place.Column.gameObject.SetActive(scores.Count > 0);
            if (scores.Count == 0) return;

            float blockHeight = BLOCK_HEIGHTS[index];
            float pointsBottom = blockHeight + GAP;
            float namesBottom = pointsBottom + POINTS_HEIGHT + GAP;
            float avatarsBottom = namesBottom + scores.Count * NAME_HEIGHT + GAP;
            float size = AvatarSize(scores.Count);

            place.Points.rectTransform.anchoredPosition = new Vector2(0f, pointsBottom);
            place.Points.text = scores[0].TotalPoints + " pts";

            for (int i = 0; i < MAX_PER_PLACE; i++)
            {
                var person = place.People[i];
                bool used = i < scores.Count;
                person.Avatar.gameObject.SetActive(used);
                person.Name.gameObject.SetActive(used);
                if (!used) continue;

                var score = scores[i];
                float x = (i - (scores.Count - 1) * 0.5f) * (size + AVATAR_SPACING);
                person.Avatar.anchoredPosition = new Vector2(x, avatarsBottom + size * 0.5f);
                float templateWidth = Mathf.Max(1f, person.Avatar.rect.width);
                person.Avatar.localScale = Vector3.one * (size / templateWidth);
                if (person.View != null) person.View.Render(score.AvatarFace, score.AvatarColor);

                // The first name sits on top of the stack.
                float nameBottom = namesBottom + (scores.Count - 1 - i) * NAME_HEIGHT;
                person.Name.rectTransform.anchoredPosition = new Vector2(0f, nameBottom);
                person.Name.text = score.DisplayName;
            }

            if (place.Crown != null)
                place.Crown.anchoredPosition = new Vector2(0f, avatarsBottom + size + CROWN_SIZE * 0.5f);
        }

        private static float AvatarSize(int count)
        {
            if (count == 1) return SOLO_AVATAR_SIZE;
            if (count == 2) return PAIR_AVATAR_SIZE;
            return TRIO_AVATAR_SIZE;
        }
        #endregion

        #region Playback
        /// <summary>Plays the entrance and fireworks once per round, if the podium is on screen.</summary>
        public void Present(int round)
        {
            if (_root == null || round == _seenRound || !_root.gameObject.activeInHierarchy) return;

            _seenRound = round;
            Play();
        }

        /// <summary>Jumps to the finished podium and stops the fireworks.</summary>
        public void Complete()
        {
            if (_root == null) return;

            _tweens.Stop(_root, MotionChannel.Fade);
            _fireworks.Stop();
        }

        /// <summary>Completes and forgets which round was shown.</summary>
        public void Reset()
        {
            Complete();
            _seenRound = 0;
        }

        private void Play()
        {
            Complete();
            Canvas.ForceUpdateCanvases();

            var entrance = DOTween.Sequence();
            // Third place first, so the winner arrives last.
            float start = 0f;
            for (int i = PLACE_COUNT - 1; i >= 0; i--)
            {
                AddPlace(entrance, _places[i], start);
                start += PLACE_STAGGER_SECONDS;
            }

            entrance.InsertCallback(FIREWORKS_START, StartFireworks);
            _tweens.Play(_root, MotionChannel.Fade, entrance, ShowFinished);
        }

        private static void AddPlace(Sequence entrance, Place place, float start)
        {
            if (place.Count == 0) return;

            AddRise(entrance, place, start);
            AddDrop(entrance, place, start + RISE_SECONDS);
            AddCrownPop(entrance, place, start + RISE_SECONDS + DROP_SECONDS);
        }

        private static void AddRise(Sequence entrance, Place place, float start)
        {
            place.Block.localScale = new Vector3(1f, 0f, 1f);
            var rise = place.Block.DOScale(Vector3.one, RISE_SECONDS);
            rise.SetEase(Ease.OutBack);
            entrance.Insert(start, rise);
        }

        private static void AddDrop(Sequence entrance, Place place, float start)
        {
            var raised = new Vector2(0f, DROP_HEIGHT);
            place.Avatars.anchoredPosition = raised;
            place.AvatarsGroup.alpha = 0f;
            place.LabelsGroup.alpha = 0f;

            var drop = DOVirtual.Float(0f, 1f, DROP_SECONDS,
                progress => place.Avatars.anchoredPosition = Vector2.LerpUnclamped(raised, Vector2.zero, progress));
            drop.SetEase(Ease.OutBounce);
            entrance.InsertCallback(start, () => place.AvatarsGroup.alpha = 1f);
            entrance.Insert(start, drop);
            entrance.Insert(start, place.LabelsGroup.DOFade(1f, LABEL_FADE_SECONDS));
        }

        private static void AddCrownPop(Sequence entrance, Place place, float start)
        {
            if (place.Crown == null) return;

            place.Crown.localScale = Vector3.zero;
            var pop = place.Crown.DOScale(Vector3.one, CROWN_SECONDS);
            pop.SetEase(Ease.OutBack);
            entrance.Insert(start, pop);
        }

        private void StartFireworks()
        {
            var anchors = new List<RectTransform>();
            var rockets = new List<int>();
            for (int i = 0; i < PLACE_COUNT; i++)
            {
                if (_places[i].Count == 0) continue;

                anchors.Add(_places[i].Block);
                rockets.Add(ROCKETS[i]);
            }

            _fireworks.Play(anchors, rockets);
        }

        private void ShowFinished()
        {
            foreach (var place in _places)
            {
                if (place.Block == null) continue;

                place.Block.localScale = Vector3.one;
                place.Avatars.anchoredPosition = Vector2.zero;
                place.AvatarsGroup.alpha = 1f;
                place.LabelsGroup.alpha = 1f;
                if (place.Crown != null) place.Crown.localScale = Vector3.one;
            }
        }
        #endregion

        #region Setup
        private void CreateRoot(RectTransform content, int siblingIndex)
        {
            _root = CreateRect("Podium", content);
            _root.SetSiblingIndex(siblingIndex);
            _root.sizeDelta = new Vector2(_root.sizeDelta.x, PODIUM_HEIGHT);

            var layout = _root.gameObject.AddComponent<LayoutElement>();
            layout.minHeight = PODIUM_HEIGHT;
            layout.preferredHeight = PODIUM_HEIGHT;
            layout.flexibleWidth = 1f;
        }

        private Place CreatePlace(int index, RectTransform avatarTemplate, TMP_Text headingStyle, TMP_Text bodyStyle,
            Sprite pedestalSprite, Sprite crown)
        {
            var place = new Place();
            int rank = index + 1;
            int column = COLUMN_OF_PLACE[index];

            place.Column = CreateRect("Place " + rank, _root);
            place.Column.anchorMin = new Vector2(column / (float)PLACE_COUNT, 0f);
            place.Column.anchorMax = new Vector2((column + 1) / (float)PLACE_COUNT, 1f);
            place.Column.offsetMin = Vector2.zero;
            place.Column.offsetMax = Vector2.zero;

            CreateBlock(place, index, headingStyle, pedestalSprite);

            place.Avatars = CreateRect("People", place.Column);
            Stretch(place.Avatars);
            place.AvatarsGroup = place.Avatars.gameObject.AddComponent<CanvasGroup>();

            var labels = CreateRect("Labels", place.Column);
            Stretch(labels);
            place.LabelsGroup = labels.gameObject.AddComponent<CanvasGroup>();

            place.Points = CreateLabel("Points", labels, headingStyle);
            PlaceAtBottom(place.Points.rectTransform, POINTS_HEIGHT);
            AutoSize(place.Points, POINTS_MIN_SIZE, POINTS_MAX_SIZE);

            for (int i = 0; i < MAX_PER_PLACE; i++)
                place.People[i] = CreatePerson(place.Avatars, labels, avatarTemplate, bodyStyle);

            if (index == 0 && crown != null) place.Crown = CreateCrown(place.Avatars, crown);
            return place;
        }

        private static void CreateBlock(Place place, int index, TMP_Text headingStyle, Sprite pedestalSprite)
        {
            place.Block = CreateRect("Pedestal", place.Column);
            place.Block.anchorMin = Vector2.zero;
            place.Block.anchorMax = new Vector2(1f, 0f);
            place.Block.pivot = new Vector2(0.5f, 0f);
            place.Block.anchoredPosition = Vector2.zero;
            place.Block.sizeDelta = new Vector2(-BLOCK_SIDE_PADDING * 2f, BLOCK_HEIGHTS[index]);

            var image = place.Block.gameObject.AddComponent<Image>();
            image.sprite = pedestalSprite;
            image.type = Image.Type.Simple;
            if (pedestalSprite != null && pedestalSprite.border != Vector4.zero)
            {
                image.type = Image.Type.Sliced;
                // Small rounded corners, so the block reads as a pedestal rather than a pill.
                image.pixelsPerUnitMultiplier = PEDESTAL_CORNER_SCALE;
            }
            image.color = BLOCK_COLORS[index];
            image.raycastTarget = false;

            var number = CreateLabel("Rank", place.Block, headingStyle);
            Stretch(number.rectTransform);
            number.fontSize = RANK_SIZE;
            number.text = (index + 1).ToString();
        }

        private static Person CreatePerson(RectTransform avatars, RectTransform labels, RectTransform avatarTemplate,
            TMP_Text bodyStyle)
        {
            var avatar = Object.Instantiate(avatarTemplate, avatars);
            avatar.name = "Avatar";
            var size = avatarTemplate.rect.size;
            avatar.anchorMin = new Vector2(0.5f, 0f);
            avatar.anchorMax = new Vector2(0.5f, 0f);
            avatar.pivot = new Vector2(0.5f, 0.5f);
            // The avatar's parts have fixed sizes, so it is resized by scale and keeps its template size.
            avatar.sizeDelta = size;

            var label = CreateLabel("Name", labels, bodyStyle);
            PlaceAtBottom(label.rectTransform, NAME_HEIGHT);
            AutoSize(label, NAME_MIN_SIZE, NAME_MAX_SIZE);

            return new Person { Avatar = avatar, View = avatar.GetComponent<AvatarView>(), Name = label };
        }

        private static RectTransform CreateCrown(RectTransform parent, Sprite crown)
        {
            var rect = CreateRect("Crown", parent);
            rect.anchorMin = new Vector2(0.5f, 0f);
            rect.anchorMax = new Vector2(0.5f, 0f);
            rect.sizeDelta = new Vector2(CROWN_SIZE, CROWN_SIZE);

            var image = rect.gameObject.AddComponent<Image>();
            image.sprite = crown;
            image.preserveAspect = true;
            image.raycastTarget = false;
            return rect;
        }

        private static TMP_Text CreateLabel(string name, Transform parent, TMP_Text style)
        {
            var rect = CreateRect(name, parent);
            var label = rect.gameObject.AddComponent<TextMeshProUGUI>();
            label.font = style.font;
            label.fontSharedMaterial = style.fontSharedMaterial;
            label.color = style.color;
            label.alignment = TextAlignmentOptions.Center;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Ellipsis;
            // Names are player text, so tags and escapes are shown as typed.
            label.richText = false;
            label.parseCtrlCharacters = false;
            label.raycastTarget = false;
            return label;
        }

        private static void AutoSize(TMP_Text label, float minimum, float maximum)
        {
            label.enableAutoSizing = true;
            label.fontSizeMin = minimum;
            label.fontSizeMax = maximum;
        }

        /// <summary>Spans the column's width, with its height measured up from anchoredPosition.</summary>
        private static void PlaceAtBottom(RectTransform rect, float height)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = new Vector2(1f, 0f);
            rect.pivot = new Vector2(0.5f, 0f);
            rect.sizeDelta = new Vector2(0f, height);
        }

        private static RectTransform CreateRect(string name, Transform parent)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            rect.gameObject.layer = parent.gameObject.layer;
            return rect;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }
        #endregion
    }
}
