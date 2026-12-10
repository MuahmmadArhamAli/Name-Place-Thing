using UnityEngine;

namespace NamePlaceThing.Bootstrap
{
    public abstract class BootstrapView : MonoBehaviour
    {
        public abstract void Initialize(IBootstrapHandler handler);
        public abstract void Render(BootstrapPresentation presentation);
        public virtual void RenderClock(double serverTime) { }
    }
}

