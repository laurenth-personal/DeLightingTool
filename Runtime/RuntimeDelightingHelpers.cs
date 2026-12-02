using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine.Delighting
{
    public static class RuntimeDelightingHelpers
    {
        static Stack<bool> s_GLsRGBWrite = new Stack<bool>();

        internal static void PushSRGBWrite(bool sRGB)
        {
            s_GLsRGBWrite.Push(GL.sRGBWrite);
#if UNITY_2018_1_OR_NEWER
            GL.sRGBWrite = sRGB;
#else
            var sRGBWriteFromQualitySettings = (QualitySettings.activeColorSpace == ColorSpace.Linear);
            GL.sRGBWrite = sRGB ? !sRGBWriteFromQualitySettings : sRGBWriteFromQualitySettings;
#endif
        }

        internal static void PopSRGBWrite()
        {
            GL.sRGBWrite = s_GLsRGBWrite.Pop();
        }

        internal static RenderTexture InstantiateRTIfRequired(RenderTexture rt, int width, int height, bool genMips, TextureWrapMode wrap)
        {
            if (rt == null || !rt.IsCreated() || rt.width != width || rt.height != height)
            {
                DeleteRTIfRequired(rt);
                rt = new RenderTexture(width, height, 0, RenderTextureFormat.ARGBFloat)
                {
                    anisoLevel = 0,
                    enableRandomWrite = true,
                    filterMode = FilterMode.Trilinear,
                    wrapMode = wrap,
                    hideFlags = HideFlags.DontSave,
                    useMipMap = genMips,
                    autoGenerateMips = genMips
                };
            }

            return rt;
        }

        internal static void DeleteRTIfRequired(RenderTexture rt)
        {
            if (rt != null)
            {
                if (RenderTexture.active == rt)
                    RenderTexture.active = null;
                UnityEngine.Object.Destroy(rt);
            }
        }
    }
}
