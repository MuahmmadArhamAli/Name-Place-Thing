using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

namespace NamePlaceThing.UI
{
    /// <summary>
    /// A short firework show made of pooled UI images: rockets rise from the given anchors and burst into
    /// sparks that fall and fade.
    /// </summary>
    internal sealed class FireworksMotion
    {
        private const float SHOW_SECONDS = 5f;
        private const float LAUNCH_WINDOW_SECONDS = 4.2f;
        private const float LAUNCH_JITTER_SECONDS = 0.15f;
        private const int MAX_LIVE_PARTICLES = 160;
        private const float ROCKET_SECONDS = 0.55f;
        private const float ROCKET_SIZE = 9f;
        private const float ROCKET_MIN_RISE = 120f;
        private const float ROCKET_MAX_RISE = 220f;
        private const float ROCKET_DRIFT = 25f;
        private const int MIN_SPARKS = 22;
        private const int MAX_SPARKS = 30;
        private const float SPARK_MIN_SIZE = 10f;
        private const float SPARK_MAX_SIZE = 15f;
        private const float SPARK_MIN_SPEED = 90f;
        private const float SPARK_MAX_SPEED = 170f;
        private const float SPARK_MIN_SECONDS = 0.9f;
        private const float SPARK_MAX_SECONDS = 1.3f;
        private const float SPARK_GRAVITY = -160f;
        private const float SPARK_END_SCALE = 0.2f;
        private const float WHITE_SPARK_CHANCE = 0.15f;

        private static readonly Color[] PALETTE =
        {
            new Color32(255, 205, 50, 255),
            new Color32(255, 100, 175, 255),
            new Color32(70, 225, 255, 255),
            new Color32(165, 240, 70, 255),
            new Color32(255, 140, 40, 255),
            new Color32(180, 120, 255, 255)
        };

        private RectTransform _layer;
        private Sprite _spark;
        private TweenRegistry _tweens;
        private readonly List<Image> _free = new();
        private readonly HashSet<Image> _live = new();

        public bool IsPlaying
        {
            get
            {
                if (_layer == null) return false;
                return _live.Count > 0 || _tweens.IsPlaying(_layer, MotionChannel.Fade);
            }
        }

        public void Initialize(RectTransform layer, Sprite spark, TweenRegistry tweens)
        {
            _layer = layer;
            _spark = spark;
            _tweens = tweens;
        }

        #region Playback
        /// <summary>
        /// Launches a firework show over the given anchors for about SHOW_SECONDS; rockets says how many each
        /// anchor gets. Restarts if already running.
        /// </summary>
        public void Play(IReadOnlyList<RectTransform> anchors, IReadOnlyList<int> rockets)
        {
            Stop();
            if (_layer == null || anchors == null || rockets == null) return;

            var show = DOTween.Sequence();
            int anchorCount = Mathf.Min(anchors.Count, rockets.Count);
            for (int i = 0; i < anchorCount; i++)
                AddLaunches(show, anchors[i], rockets[i], (float)i / anchorCount);

            // Holds the show open for its full length.
            show.InsertCallback(SHOW_SECONDS, () => { });
            _tweens.Play(_layer, MotionChannel.Fade, show, null);
        }

        /// <summary>Ends the show and returns every particle to the pool.</summary>
        public void Stop()
        {
            if (_layer == null) return;

            _tweens.Stop(_layer, MotionChannel.Fade);
            var particles = new List<Image>(_live);
            foreach (var particle in particles)
            {
                if (particle == null) continue;

                _tweens.Stop(particle, MotionChannel.Position);
                Release(particle);
            }

            _live.Clear();
        }

        private void AddLaunches(Sequence show, RectTransform anchor, int count, float phase)
        {
            if (anchor == null || count <= 0) return;

            float spacing = LAUNCH_WINDOW_SECONDS / count;
            for (int i = 0; i < count; i++)
            {
                float jitter = Random.Range(-LAUNCH_JITTER_SECONDS, LAUNCH_JITTER_SECONDS);
                float time = Mathf.Max(0f, (i + phase) * spacing + jitter);
                show.InsertCallback(time, () => LaunchRocket(anchor));
            }
        }
        #endregion

        #region Particles
        private void LaunchRocket(RectTransform anchor)
        {
            if (anchor == null || !anchor.gameObject.activeInHierarchy) return;
            if (_live.Count >= MAX_LIVE_PARTICLES) return;

            var top = new Vector2(anchor.rect.center.x, anchor.rect.yMax);
            Vector2 start = _layer.InverseTransformPoint(anchor.TransformPoint(top));
            var rise = new Vector2(Random.Range(-ROCKET_DRIFT, ROCKET_DRIFT),
                Random.Range(ROCKET_MIN_RISE, ROCKET_MAX_RISE));
            Vector2 end = start + rise;

            var rocket = Acquire(Color.white, ROCKET_SIZE, start);
            var climb = DOVirtual.Float(0f, 1f, ROCKET_SECONDS,
                progress => rocket.rectTransform.localPosition = Vector2.Lerp(start, end, progress));
            climb.SetEase(Ease.OutQuad);

            // Stopping the flight kills the sequence, so only a finished climb bursts.
            var flight = DOTween.Sequence();
            flight.Append(climb);
            flight.AppendCallback(() => Burst(end));
            _tweens.Play(rocket, MotionChannel.Position, flight, () => Release(rocket));
        }

        private void Burst(Vector2 center)
        {
            int count = Random.Range(MIN_SPARKS, MAX_SPARKS + 1);
            if (_live.Count + count > MAX_LIVE_PARTICLES) return;

            var color = PALETTE[Random.Range(0, PALETTE.Length)];
            for (int i = 0; i < count; i++)
            {
                var sparkColor = color;
                if (Random.value < WHITE_SPARK_CHANCE) sparkColor = Color.white;
                LaunchSpark(center, sparkColor);
            }
        }

        private void LaunchSpark(Vector2 center, Color color)
        {
            float angle = Random.Range(0f, Mathf.PI * 2f);
            float speed = Random.Range(SPARK_MIN_SPEED, SPARK_MAX_SPEED);
            var velocity = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * speed;
            float life = Random.Range(SPARK_MIN_SECONDS, SPARK_MAX_SECONDS);
            float size = Random.Range(SPARK_MIN_SIZE, SPARK_MAX_SIZE);

            var spark = Acquire(color, size, center);
            var motion = DOVirtual.Float(0f, 1f, life,
                progress => MoveSpark(spark, center, velocity, color, progress, progress * life));
            motion.SetEase(Ease.Linear);
            _tweens.Play(spark, MotionChannel.Position, motion, () => Release(spark));
        }

        private static void MoveSpark(Image spark, Vector2 center, Vector2 velocity, Color color, float progress,
            float seconds)
        {
            var fall = new Vector2(0f, 0.5f * SPARK_GRAVITY * seconds * seconds);
            spark.rectTransform.localPosition = center + velocity * seconds + fall;
            spark.rectTransform.localScale = Vector3.one * Mathf.Lerp(1f, SPARK_END_SCALE, progress);
            color.a = 1f - progress * progress;
            spark.color = color;
        }
        #endregion

        #region Pool
        private Image Acquire(Color color, float size, Vector2 position)
        {
            Image particle = null;
            while (particle == null && _free.Count > 0)
            {
                int last = _free.Count - 1;
                particle = _free[last];
                _free.RemoveAt(last);
            }

            if (particle == null) particle = CreateParticle();

            var rect = particle.rectTransform;
            rect.sizeDelta = new Vector2(size, size);
            rect.localScale = Vector3.one;
            rect.localPosition = position;
            particle.color = color;
            particle.gameObject.SetActive(true);
            _live.Add(particle);
            return particle;
        }

        private void Release(Image particle)
        {
            // Only a live particle goes back, so it can never be pooled twice.
            if (!_live.Remove(particle) || particle == null) return;

            particle.gameObject.SetActive(false);
            _free.Add(particle);
        }

        private Image CreateParticle()
        {
            var item = new GameObject("Spark", typeof(RectTransform), typeof(Image));
            item.layer = _layer.gameObject.layer;
            item.transform.SetParent(_layer, false);

            var image = item.GetComponent<Image>();
            image.sprite = _spark;
            image.preserveAspect = true;
            image.raycastTarget = false;
            return image;
        }
        #endregion
    }
}
