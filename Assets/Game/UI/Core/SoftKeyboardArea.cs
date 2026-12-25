using UnityEngine;

namespace NamePlaceThing.UI
{
    /// <summary>Reads how much of the screen bottom the phone keyboard covers, in screen pixels.</summary>
    public sealed class SoftKeyboardArea
    {
        // Below this share of the screen the covered strip is the navigation bar, not a keyboard.
        private const float MINIMUM_KEYBOARD_SHARE = 0.12f;

#if UNITY_ANDROID && !UNITY_EDITOR
        private AndroidJavaObject _decorView;
        private AndroidJavaObject _visibleFrame;
        private bool _frameUnavailable;
#endif

        #region Reading
        /// <param name="simulatedShare">Editor only: the screen share to treat as keyboard while a field is open.</param>
        public float ReadHeight(bool fieldOpen, float simulatedShare)
        {
            if (!fieldOpen) return 0f;

#if UNITY_EDITOR
            return Screen.height * Mathf.Clamp01(simulatedShare);
#else
            float reported = TouchScreenKeyboard.visible ? TouchScreenKeyboard.area.height : 0f;
            float measured = ReadPlatformHeight();
            float height = Mathf.Max(reported, measured);
            bool isKeyboard = height >= Screen.height * MINIMUM_KEYBOARD_SHARE;
            return isKeyboard ? height : 0f;
#endif
        }

        private float ReadPlatformHeight()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            // TouchScreenKeyboard.area is often empty on Android with the native input hidden, so the visible
            // display frame of the window tells how far the keyboard reaches up.
            if (_frameUnavailable) return 0f;

            try
            {
                if (_decorView == null)
                {
                    using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                    using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                    using var window = activity.Call<AndroidJavaObject>("getWindow");
                    _decorView = window.Call<AndroidJavaObject>("getDecorView");
                    _visibleFrame = new AndroidJavaObject("android.graphics.Rect");
                }

                _decorView.Call("getWindowVisibleDisplayFrame", _visibleFrame);
                int viewHeight = _decorView.Call<int>("getHeight");
                int visibleBottom = _visibleFrame.Get<int>("bottom");
                if (viewHeight <= 0) return 0f;

                float coveredShare = (viewHeight - visibleBottom) / (float)viewHeight;
                return Mathf.Max(0f, coveredShare) * Screen.height;
            }
            catch (System.Exception exception)
            {
                Debug.LogWarning("[Keyboard] Could not read the visible display frame: " + exception.Message);
                _frameUnavailable = true;
                return 0f;
            }
#else
            return 0f;
#endif
        }
        #endregion
    }
}
