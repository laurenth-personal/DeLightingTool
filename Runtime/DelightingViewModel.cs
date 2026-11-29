using System;
using UnityEngine;

namespace UnityEngine.Delighting
{
    [Serializable]
    public sealed class RuntimeDelightingSettings
    {
        public bool switchYZaxes;
        public float smoothNormals;
        public float removeHighlights = 0.3f;
        public float removeDarkNoise;
        public float separateDarkAreas;
        public float forceLocalDelighting;

        public float compareViewLerp = 0.5f;
        public DelightingViewMode leftViewMode = DelightingViewMode.Base;
        public DelightingViewMode rightViewMode = DelightingViewMode.BaseUnlit;
        public bool overrideReferenceZone;
        public float latLongExposure = 1f;
        public Vector2 exposureGizmoPosition;
        public float exposureGizmoRadius = 256f;

        public RenderTexture previewTexture;
        public RenderTexture latLongA;
        public RenderTexture bakedLUT;

        [NonSerialized]
        internal ComputeBuffer latLongAverage;

        internal void Reset()
        {
            smoothNormals = 0f;
            removeDarkNoise = 0f;
            removeHighlights = 0.3f;
            separateDarkAreas = 0f;
            forceLocalDelighting = 0f;

            exposureGizmoRadius = 256f;
            exposureGizmoPosition = Vector2.zero;
            compareViewLerp = 0.5f;
        }
    }
}
