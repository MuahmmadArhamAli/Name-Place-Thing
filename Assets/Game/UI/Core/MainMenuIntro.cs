using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

namespace NamePlaceThing.UI
{
    /// <summary>Pops the main menu pieces in one by one on launch and after leaving a room.</summary>
    internal sealed class MainMenuIntro : ITapCatcherHandler
    {
        private const float START_DELAY_SECONDS = 0.1f;
        private const float POP_SECONDS = 0.18f;
        private const float STAGGER_SECONDS = 0.08f;

        private TweenRegistry _tweens;
        private GameObject _menu;
        private CanvasGroup _group;
        private GameObject _tapCatcher;
        private bool _pending;

        public void Initialize(GameObject menu, Transform overlayParent, TweenRegistry tweens)
        {
            _tweens = tweens;
            _menu = menu;
            if (_menu == null) return;

            _group = _menu.GetComponent<CanvasGroup>();
            if (_group == null) _group = _menu.AddComponent<CanvasGroup>();
            CreateTapCatcher(overlayParent);
        }

        #region Playback
        public void Request()
        {
            _pending = true;
        }

        public void Present(bool connected, bool busy)
        {
            if (_menu == null) return;

            if (connected) _pending = false;
            if (connected || busy)
            {
                Complete();
                return;
            }

            if (!_pending || !_menu.activeInHierarchy) return;

            _pending = false;
            Play();
        }

        public void OnTapCaught()
        {
            Complete();
        }

        private void Play()
        {
            var menu = _menu.transform;
            _tweens.Stop(menu, MotionChannel.Scale);
            var pieces = new List<Transform>();
            var restingScales = new List<Vector3>();
            var intro = DOTween.Sequence();
            foreach (Transform piece in menu)
            {
                if (!piece.gameObject.activeSelf) continue;

                var resting = piece.localScale;
                float startTime = START_DELAY_SECONDS + pieces.Count * STAGGER_SECONDS;
                piece.localScale = Vector3.zero;
                var pop = piece.DOScale(resting, POP_SECONDS);
                pop.SetEase(Ease.OutBack);
                intro.Insert(startTime, pop);
                pieces.Add(piece);
                restingScales.Add(resting);
            }

            _group.blocksRaycasts = false;
            _tapCatcher.SetActive(true);
            _tapCatcher.transform.SetAsLastSibling();
            _tweens.Play(menu, MotionChannel.Scale, intro, () => ShowFinished(pieces, restingScales));
        }

        private void Complete()
        {
            if (_menu != null) _tweens.Stop(_menu.transform, MotionChannel.Scale);
        }

        private void ShowFinished(List<Transform> pieces, List<Vector3> restingScales)
        {
            for (int i = 0; i < pieces.Count; i++)
                if (pieces[i] != null) pieces[i].localScale = restingScales[i];
            if (_group != null) _group.blocksRaycasts = true;
            if (_tapCatcher != null) _tapCatcher.SetActive(false);
        }
        #endregion

        #region Setup
        private void CreateTapCatcher(Transform overlayParent)
        {
            _tapCatcher = new GameObject("Menu Intro Tap Catcher", typeof(RectTransform), typeof(Image), typeof(TapCatcher));
            var rect = (RectTransform)_tapCatcher.transform;
            rect.SetParent(overlayParent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            _tapCatcher.GetComponent<Image>().color = Color.clear;
            _tapCatcher.GetComponent<TapCatcher>().Initialize(this);
            _tapCatcher.SetActive(false);
        }
        #endregion
    }
}
