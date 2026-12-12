using UnityEngine;

namespace DoomsdayMUST.PublicRender
{
    [DisallowMultipleComponent]
    public sealed class CaptureVisualOwner : MonoBehaviour
    {
        [SerializeField] private Renderer[] baseSurfaces;
        private bool[] previousVisibility;

        // Call from the capture selector after readiness and view coverage are known.
        public void SetReplacementVisible(bool visible)
        {
            if (visible && isActiveAndEnabled && previousVisibility == null)
                HideBaseSurfaces();
            else if (!visible)
                RestoreBaseSurfaces();
        }

        private void HideBaseSurfaces()
        {
            if (baseSurfaces == null || baseSurfaces.Length == 0)
                return;

            previousVisibility = new bool[baseSurfaces.Length];
            // Snapshot first so duplicate entries preserve the original state.
            for (int i = 0; i < baseSurfaces.Length; i++)
                if (baseSurfaces[i] != null)
                    previousVisibility[i] = baseSurfaces[i].forceRenderingOff;

            foreach (var surface in baseSurfaces)
                if (surface != null)
                    surface.forceRenderingOff = true;
        }

        private void RestoreBaseSurfaces()
        {
            if (previousVisibility == null)
                return;
            for (int i = 0; i < baseSurfaces.Length; i++)
                if (baseSurfaces[i] != null)
                    baseSurfaces[i].forceRenderingOff = previousVisibility[i];
            previousVisibility = null;
        }

        private void OnDisable() => RestoreBaseSurfaces();
    }
}
