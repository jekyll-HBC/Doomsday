using UnityEngine;

namespace DoomsdayMUST.PublicRender
{
    public sealed class BaselineComparison : MonoBehaviour
    {
        [System.Serializable]
        public struct Surface
        {
            public MeshRenderer renderer;
            public Material legacy;
            public Material baseline;
        }

        public Camera[] cameras;
        public Light sun;
        public Cubemap reflection;
        public Surface[] surfaces;
        public GameObject testPavement;
    }
}

