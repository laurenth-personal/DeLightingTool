using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Assertions;

namespace UnityEngine.Delighting
{

    public class RuntimeDelightingService : MonoBehaviour, IDisposable
    {
        public Texture2D baseTexture;
        public Texture2D normalsTexture;
        public Texture2D bentNormalsTexture;
        public Texture2D ambientOcclusionTexture;
        public Texture2D positionTexture;
        public Texture2D maskTexture;

        public ComputeShader s_LUTGatherArrayComputeShader = null;
        ComputeShader kLUTGatherArrayComputeShader
        {
            get { return s_LUTGatherArrayComputeShader ?? (s_LUTGatherArrayComputeShader = Resources.Load<ComputeShader>("LUTArrayGather")); }
        }
        public ComputeShader s_LatLongArrayGatherComputeShader = null;
        ComputeShader kLatLongArrayGatherComputeShader
        {
            get { return s_LatLongArrayGatherComputeShader ?? (s_LatLongArrayGatherComputeShader = Resources.Load<ComputeShader>("LatLongArrayGather")); }
        }
        public ComputeShader s_LatLongAverageComputeShader = null;
        ComputeShader kLatLongAverageComputeShader
        {
            get { return s_LatLongAverageComputeShader ?? (s_LatLongAverageComputeShader = Resources.Load<ComputeShader>("LatLongAverage")); }
        }
        public ComputeShader s_CleanBufferShader = null;
        ComputeShader kCleanBufferShader
        {
            get { return s_CleanBufferShader ?? (s_CleanBufferShader = Resources.Load<ComputeShader>("CleanBuffer")); }
        }


        static Material s_PreviewMaterial = null;
        static Material kPreviewMaterial { get { return s_PreviewMaterial ?? (s_PreviewMaterial = new Material(Shader.Find("Hidden/Delighter/Preview")) { hideFlags = HideFlags.DontSave }); } }
        static Material s_ApplyLUTArrayMaterial = null;
        static Material kApplyLUTArrayMaterial { get { return s_ApplyLUTArrayMaterial ?? (s_ApplyLUTArrayMaterial = new Material(Shader.Find("Hidden/Delighter/ApplyLUTArray")) { hideFlags = HideFlags.DontSave }); } }
        static Material s_CleanLutMaterial = null;
        static Material kNormLutMaterial { get { return s_CleanLutMaterial ?? (s_CleanLutMaterial = new Material(Shader.Find("Hidden/Delighter/NormalizeLut")) { hideFlags = HideFlags.DontSave }); } }
        static Material s_LatLongNormMaterial = null;
        static Material kLatLongNormMaterial { get { return s_LatLongNormMaterial ?? (s_LatLongNormMaterial = new Material(Shader.Find("Hidden/Delighter/LatLongNorm")) { hideFlags = HideFlags.DontSave }); } }
        static Material s_LightRemFromLLArrayMaterial = null;
        static Material kLightRemFromLLArrayMaterial { get { return s_LightRemFromLLArrayMaterial ?? (s_LightRemFromLLArrayMaterial = new Material(Shader.Find("Hidden/Delighter/LightRemFromLLArray")) { hideFlags = HideFlags.DontSave }); } }
        static Material s_ColorCorrectionMaterial = null;
        static Material kColorCorrectionMaterial { get { return s_ColorCorrectionMaterial ?? (s_ColorCorrectionMaterial = new Material(Shader.Find("Hidden/Delighter/ColorCorrection")) { hideFlags = HideFlags.DontSave }); } }
        static Material s_RecoverAO = null;
        static Material kRecoverAO { get { return s_RecoverAO ?? (s_RecoverAO = new Material(Shader.Find("Hidden/Delighter/AOrecover")) { hideFlags = HideFlags.DontSave }); } }


        static Material s_LatLongPreviewMaterial = null;
        static Material latLongPreviewMaterial { get { return s_LatLongPreviewMaterial ?? (s_LatLongPreviewMaterial = new Material(Shader.Find("Hidden/Delighter/LatLongPreview")) { hideFlags = HideFlags.DontSave }); } }

        internal static Material GetLatLongMaterial(
            Texture latLongA, 
            Texture normal,
            ComputeBuffer averageColor,
            bool useExposure,
            float exposure,
            Vector4 exposureParams,
            bool exportMode)
        {
            latLongPreviewMaterial.SetTexture("_latLong", latLongA);
            latLongPreviewMaterial.SetTexture("_SourceNM", normal);
            latLongPreviewMaterial.SetFloat("_Exposure", exposure);
            latLongPreviewMaterial.SetFloat("_Export", exportMode ? 1 : 0);
            latLongPreviewMaterial.SetVector("_SafetyZoneParams", exposureParams);
            latLongPreviewMaterial.SetInt("_UseSaftyZone", useExposure ? 1 : 0);
            latLongPreviewMaterial.SetBuffer("_AverageColor", averageColor);

#if UNITY_2018_1_OR_NEWER
            latLongPreviewMaterial.EnableKeyword("LINEAR_OUTPUT");
#else
            latLongPreviewMaterial.DisableKeyword("LINEAR_OUTPUT");
#endif

            return latLongPreviewMaterial;
        }

        const int kGridSize = 1;
        const int kEnvSize = 64;

        [SerializeField]
        RuntimeDelightingSettings m_Settings = new RuntimeDelightingSettings();

        public RuntimeDelightingSettings settings { get { return m_Settings; } }
        RuntimeDelightingSettings vm { get { return m_Settings; } }

        Vector4 safetyZoneParams
        {
            get
            {
                var width = bentNormalsTexture != null ? bentNormalsTexture.width : 0;
                var height = bentNormalsTexture != null ? bentNormalsTexture.height : 0;
                return new Vector4(
                    width > 0 ? vm.exposureGizmoPosition.x / width : 0f,
                    height > 0 ? 1f - vm.exposureGizmoPosition.y / height : 0f,
                    vm.exposureGizmoRadius,
                    vm.switchYZaxes ? 1f : 0f);
            }
        }

        RenderTexture m_Result = null;
        RenderTexture m_ColorCorrect = null;
        RenderTexture m_AOCorrected = null;
        public Texture result { get { return m_ColorCorrect; } }
        ComputeBuffer m_LatLongArray = null;
        ComputeBuffer m_LutArrayGather = null;

        void Awake()
        {
            if (m_Settings == null)
                m_Settings = new RuntimeDelightingSettings();
        }

        public void Dispose()
        {
            RuntimeDelightingHelpers.DeleteRTIfRequired(m_Result);
            m_Result = null;
            RuntimeDelightingHelpers.DeleteRTIfRequired(m_AOCorrected);
            m_AOCorrected = null;
            RuntimeDelightingHelpers.DeleteRTIfRequired(m_ColorCorrect);
            m_ColorCorrect = null;
            RuntimeDelightingHelpers.DeleteRTIfRequired(vm.previewTexture);
            vm.previewTexture = null;
            RuntimeDelightingHelpers.DeleteRTIfRequired(vm.latLongA);
            vm.latLongA = null;
            RuntimeDelightingHelpers.DeleteRTIfRequired(vm.bakedLUT);
            vm.bakedLUT = null;


            if (m_LatLongArray != null)
            {
                m_LatLongArray.Release();
                m_LatLongArray = null;
            }
            if (vm.latLongAverage != null)
            {
                vm.latLongAverage.Release();
                vm.latLongAverage = null;
            }
            if (m_LutArrayGather != null)
            {
                m_LutArrayGather.Release();
                m_LutArrayGather = null;
            }

        }

        void OnDestroy()
        {
            Dispose();
        }

#region API
        public Delighting.ErrorCode ValidateInputs()
        {
            var result = Delighting.ErrorCode.NoErrors;
            if (baseTexture == null)
                result |= Delighting.ErrorCode.MissingBaseTexture;
            if (normalsTexture == null)
                result |= Delighting.ErrorCode.MissingNormalsTexture;
            if (bentNormalsTexture == null)
                result |= Delighting.ErrorCode.MissingBentNormalsTexture;
            if (ambientOcclusionTexture == null)
                result |= Delighting.ErrorCode.MissingAmbientOcclusionTexture;

            var checkSize = baseTexture != null;
            if (checkSize)
            {
                var width = baseTexture.width;
                var height = baseTexture.height;

                if (normalsTexture != null
                    && (normalsTexture.width != width || normalsTexture.height != height))
                    result |= Delighting.ErrorCode.WrongSizeNormalsTexture;

                if (bentNormalsTexture != null
                    && (bentNormalsTexture.width != width || bentNormalsTexture.height != height))
                    result |= Delighting.ErrorCode.WrongSizeBentNormalsTexture;

                if (ambientOcclusionTexture != null
                    && (ambientOcclusionTexture.width != width || ambientOcclusionTexture.height != height))
                    result |= Delighting.ErrorCode.WrongSizeAmbientOcclusionTexture;

                if (positionTexture != null
                    && (positionTexture.width != width || positionTexture.height != height))
                    result |= Delighting.ErrorCode.WrongSizePositionTexture;

                if (maskTexture != null
                    && (maskTexture.width != width || maskTexture.height != height))
                    result |= Delighting.ErrorCode.WrongSizeMaskTexture;
            }

            if (QualitySettings.activeColorSpace != ColorSpace.Linear)
                result |= Delighting.ErrorCode.ColorSpaceNotLinear;

            return result;
        }

        public Coroutine ProcessAsync(Delighting.ProcessArgs args, Action<Delighting.IProcessOperation> onComplete)
        {
            if (onComplete == null)
                throw new ArgumentNullException(nameof(onComplete));

            if (args.fromStep != Delighting.ProcessStep.Gather
                && args.fromStep != Delighting.ProcessStep.Delight
                && args.fromStep != Delighting.ProcessStep.ColorCorrection)
                throw new ArgumentOutOfRangeException(nameof(args), "fromStep must be Gather, Delight, or ColorCorrection.");
            if (args.fromStep != Delighting.ProcessStep.Gather && m_LatLongArray == null)
                throw new InvalidOperationException("Run a Gather process before continuing from a later step.");

            return StartCoroutine(ProcessRoutine(args, onComplete));
        }

        IEnumerator ProcessRoutine(Delighting.ProcessArgs args, Action<Delighting.IProcessOperation> onComplete)
        {
            var error = ValidateInputs();
            if (error != Delighting.ErrorCode.NoErrors)
            {
                onComplete(new ProcessOperation { error = error });
                yield break;
            }

            var process = DoProcess(args);
            while (process.MoveNext())
            {
                var operation = process.Current as Delighting.IProcessOperation;
                if (operation != null)
                {
                    onComplete(operation);
                    yield break;
                }

                yield return process.Current;
            }
        }

        public Delighting.ErrorCode RenderPreview()
        {
            var error = ValidateInputs();
            if (result == null)
                error |= Delighting.ErrorCode.PreviewNotAvailable;
            if (error != Delighting.ErrorCode.NoErrors)
                return error;

            // Prepare RT target
            vm.previewTexture = RuntimeDelightingHelpers.InstantiateRTIfRequired(vm.previewTexture, result.width, result.height, false, TextureWrapMode.Clamp);

            // Store local variables
            var previewTexture = vm.previewTexture;
            var delighted = result;
            var leftViewMode = vm.leftViewMode;
            var rightViewMode = vm.rightViewMode;
            var compareViewLerp = vm.compareViewLerp;
            var inputBaseTexture = baseTexture;
            var inputNormalsTexture = normalsTexture;
            var inputBentNormalsTexture = bentNormalsTexture;
            var inputAmbientOcclusionTexture = ambientOcclusionTexture;
            var inputMaskTexture = maskTexture;

            // Material setup
            kPreviewMaterial.SetFloat("_ComparePos", compareViewLerp);
            SetupPreviewMaterial("Left", leftViewMode, inputBaseTexture, delighted, inputNormalsTexture, inputBentNormalsTexture, inputAmbientOcclusionTexture, inputMaskTexture);
            SetupPreviewMaterial("Right", rightViewMode, inputBaseTexture, delighted, inputNormalsTexture, inputBentNormalsTexture, inputAmbientOcclusionTexture, inputMaskTexture);

            var oldRt = RenderTexture.active;
            Graphics.Blit(null, previewTexture, kPreviewMaterial, 0);
            RenderTexture.active = oldRt;

            return Delighting.ErrorCode.NoErrors;
        }

        public void Reset()
        {
            vm.Reset();
            baseTexture = null;
            normalsTexture = null;
            bentNormalsTexture = null;
            ambientOcclusionTexture = null;
            positionTexture = null;
            maskTexture = null;
        }

        public void ResetReferenceGizmo()
        {
            if (baseTexture != null)
            {
                vm.exposureGizmoPosition = new Vector2(baseTexture.width * 0.5f, baseTexture.height * 0.5f);
                vm.exposureGizmoRadius = Mathf.Min(baseTexture.width * 0.1f, baseTexture.height * 0.1f);
            }
            else
            {
                vm.exposureGizmoPosition = Vector2.zero;
                vm.exposureGizmoRadius = 256;
            }
        }

        IEnumerator DoProcess(Delighting.ProcessArgs args)
        {
            if (args.fromStep == Delighting.ProcessStep.Gather)
            {
                m_Result = RuntimeDelightingHelpers.InstantiateRTIfRequired(m_Result, baseTexture.width, baseTexture.height, true, TextureWrapMode.Clamp);
                m_AOCorrected = RuntimeDelightingHelpers.InstantiateRTIfRequired(m_AOCorrected, ambientOcclusionTexture.width, ambientOcclusionTexture.height, true, TextureWrapMode.Clamp);
                vm.latLongA = RuntimeDelightingHelpers.InstantiateRTIfRequired(vm.latLongA, kEnvSize, kEnvSize / 2, false, TextureWrapMode.Clamp);
                vm.bakedLUT = RuntimeDelightingHelpers.InstantiateRTIfRequired(vm.bakedLUT, 64, 64, false, TextureWrapMode.Clamp);
                yield return null;

                var globalLatLong = vm.latLongA;
                if (m_LatLongArray != null)
                {
                    m_LatLongArray.Release();
                    m_LatLongArray = null;
                }
                if (vm.latLongAverage != null)
                {
                    vm.latLongAverage.Release();
                    vm.latLongAverage = null;
                }

                processAOrecover();
                yield return null;

                m_LatLongArray = GatherLLArray(globalLatLong.width, globalLatLong.height);
                CleanBuffer(m_LatLongArray, 1);
                yield return null;

                NormalizeLatLong(m_LatLongArray, globalLatLong);
                yield return null;

                vm.latLongAverage = AverageLatLong(globalLatLong);
                yield return null;
            }

            if (args.fromStep == Delighting.ProcessStep.Delight
                || args.fromStep == Delighting.ProcessStep.Gather)
            {
                Assert.IsNotNull(m_LatLongArray);
                Assert.IsNotNull(vm.latLongAverage);

                if (m_LutArrayGather != null)
                {
                    m_LutArrayGather.Release();
                    m_LutArrayGather = null;
                }

                DelightingArray(m_Result, m_LatLongArray, vm.latLongAverage, kEnvSize, kEnvSize / 2);
                yield return null;

                m_LutArrayGather = GatherLUTArray(true, vm.bakedLUT.width, vm.bakedLUT.height);
                CleanBuffer(m_LutArrayGather, 1);
                yield return null;

                NormalizeLUT(m_LutArrayGather, vm.bakedLUT);
                yield return null;

                ApplyLUTArray(m_Result, m_LutArrayGather, vm.latLongAverage, vm.bakedLUT.width, vm.bakedLUT.height, kGridSize);
                yield return null;
            }

            if (args.fromStep == Delighting.ProcessStep.Delight
                || args.fromStep == Delighting.ProcessStep.Gather
                || args.fromStep == Delighting.ProcessStep.ColorCorrection)
            {
                m_ColorCorrect = RuntimeDelightingHelpers.InstantiateRTIfRequired(m_ColorCorrect, baseTexture.width, baseTexture.height, false, TextureWrapMode.Clamp);
                ColorCorrection(m_ColorCorrect, m_LatLongArray, vm.latLongAverage, kEnvSize, kEnvSize / 2);
                yield return null;
            }

            yield return new ProcessOperation()
            {
                error = Delighting.ErrorCode.NoErrors,
                result = args.calculateResult ? CreateDelightedTextureFromResult() : null
            };
        }

#endregion

        
        public Texture2D CreateDelightedTextureFromResult()
        {
            if (m_ColorCorrect == null)
                throw new InvalidOperationException("Process the input textures before creating the delighted texture.");

            var temporaryRT = RenderTexture.GetTemporary(m_ColorCorrect.width, m_ColorCorrect.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
#if UNITY_2018_1_OR_NEWER
            RuntimeDelightingHelpers.PushSRGBWrite(true);
#else
            RuntimeDelightingHelpers.PushSRGBWrite(false);
#endif
            RenderTexture previous = RenderTexture.active;
            try
            {
                Graphics.Blit(m_ColorCorrect, temporaryRT);
                var exportedUnlit = new Texture2D(m_ColorCorrect.width, m_ColorCorrect.height, TextureFormat.ARGB32, false, false);
                RenderTexture.active = temporaryRT;
                exportedUnlit.ReadPixels(new Rect(0, 0, m_ColorCorrect.width, m_ColorCorrect.height), 0, 0, false);
                exportedUnlit.Apply();
                return exportedUnlit;
            }
            finally
            {
                RenderTexture.active = previous;
                RuntimeDelightingHelpers.PopSRGBWrite();
                RenderTexture.ReleaseTemporary(temporaryRT);
            }
        }

        public Texture2D CreateEnvMapTextureFromResult()
        {
            if (m_ColorCorrect == null || vm.latLongA == null || vm.latLongAverage == null)
                throw new InvalidOperationException("Process the input textures before creating the environment map.");

            var mat = GetLatLongMaterial(
            vm.latLongA,
            normalsTexture,
            vm.latLongAverage,
            vm.overrideReferenceZone,
            vm.latLongExposure,
            safetyZoneParams,
            true);

            var temporaryRT = RenderTexture.GetTemporary(vm.latLongA.width, vm.latLongA.height, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            RuntimeDelightingHelpers.PushSRGBWrite(false);
            RenderTexture previous = RenderTexture.active;
            try
            {
                Graphics.Blit(null, temporaryRT, mat, 0);
                var exportedLatLong = new Texture2D(vm.latLongA.width, vm.latLongA.height, TextureFormat.RGBAFloat, false, true);
                RenderTexture.active = temporaryRT;
                exportedLatLong.ReadPixels(new Rect(0, 0, vm.latLongA.width, vm.latLongA.height), 0, 0, false);
                exportedLatLong.Apply();
                return exportedLatLong;
            }
            finally
            {
                RenderTexture.active = previous;
                RuntimeDelightingHelpers.PopSRGBWrite();
                RenderTexture.ReleaseTemporary(temporaryRT);
            }
        }

        static void SetupPreviewMaterial(
            string suffix, 
            DelightingViewMode viewMode, 
            Texture2D baseTexture, 
            Texture delighted, 
            Texture2D normalsTexture, 
            Texture2D bentNormalsTexture, 
            Texture2D ambientOcclusionTexture,
            Texture2D maskTexture)
        {
            switch (viewMode)
            {
                case DelightingViewMode.Base:
                    kPreviewMaterial.SetTexture("_View" + suffix, baseTexture);
                    kPreviewMaterial.SetFloat("_AlphaDisplay" + suffix, 0);
                    break;
                case DelightingViewMode.BaseUnlit:
                    kPreviewMaterial.SetTexture("_View" + suffix, delighted);
                    kPreviewMaterial.SetFloat("_AlphaDisplay" + suffix, 0);
                    break;
                case DelightingViewMode.Normals:
                    kPreviewMaterial.SetTexture("_View" + suffix, normalsTexture);
                    kPreviewMaterial.SetFloat("_AlphaDisplay" + suffix, 0);
                    break;
                case DelightingViewMode.BentNormals:
                    kPreviewMaterial.SetTexture("_View" + suffix, bentNormalsTexture);
                    kPreviewMaterial.SetFloat("_AlphaDisplay" + suffix, 0);
                    break;
                case DelightingViewMode.AmbientOcclusion:
                    kPreviewMaterial.SetTexture("_View" + suffix, ambientOcclusionTexture);
                    kPreviewMaterial.SetFloat("_AlphaDisplay" + suffix, 0);
                    break;
                case DelightingViewMode.BaseAlpha:
                    kPreviewMaterial.SetTexture("_View" + suffix, baseTexture);
                    kPreviewMaterial.SetFloat("_AlphaDisplay" + suffix, 1);
                    break;
                case DelightingViewMode.Mask:
                    kPreviewMaterial.SetTexture("_View" + suffix, maskTexture);
                    kPreviewMaterial.SetFloat("_AlphaDisplay" + suffix, 0);
                    break;
            }
        }

        // Renderloop Functions -----------------------------------------------------------------------------


       void processAOrecover()
        {
            var material = kRecoverAO;
            material.SetTexture("_BaseColor", baseTexture);
            material.SetTexture("_AO", ambientOcclusionTexture);
            material.SetFloat("_AOrecover", vm.separateDarkAreas);

            Graphics.Blit(null, m_AOCorrected, material, 0);
        }


        ComputeBuffer GatherLLArray(int outWidth, int outHeight)
        {
            int slices = 4681;
            int bufferSize = outWidth * outHeight * slices;
            int bufferStride = sizeof(uint) * 4;

            var latLongArray = new ComputeBuffer(bufferSize, bufferStride);
            latLongArray.SetData(new int[bufferSize * 4]);

            var cs = kLatLongArrayGatherComputeShader;
            int kernel = cs.FindKernel("KLatLongArrayGather");
            cs.SetBuffer(kernel, "_LatLongArray", latLongArray);
            cs.SetTexture(kernel, "_SourceBase", baseTexture);
            cs.SetTexture(kernel, "_SourceNM", normalsTexture);
            //cs.SetTexture(kernel, "_SourceAO", ambientOcclusionTexture);
            cs.SetTexture(kernel, "_SourceAO", m_AOCorrected);
            cs.SetVector("_TextureSizes", new Vector4(baseTexture.width, baseTexture.height, outWidth, outHeight));
            cs.SetBool("_SwitchYZ", vm.switchYZaxes);



            if (maskTexture != null)
            {
                cs.SetTexture(kernel, "_SourceMask", maskTexture);
                cs.SetBool("_ValidMask", true);
            }
            else
            {
                cs.SetBool("_ValidMask", false);
            }

            if (positionTexture != null)
            {
                cs.SetTexture(kernel, "_SourcePos", positionTexture);
                cs.SetBool("_ValidPosition", true);
            }
            else
            {
                cs.SetBool("_ValidPosition", false);
            }


            cs.Dispatch(kernel, Mathf.CeilToInt(baseTexture.width / 32f), Mathf.CeilToInt(baseTexture.height / 32f), 1);

            return latLongArray;
        }


        void CleanBuffer(ComputeBuffer _buffer, int threshold)
        {
            const uint k_MaxDispatchCount = 65535;
            
            var cs = kCleanBufferShader;
            int kernel = cs.FindKernel("KClean");
            cs.SetBuffer(kernel, "_Buffer", _buffer);
            cs.SetInt("_Threshold", threshold);

            var dispatchSize = _buffer.count / 32;

            var dispatchCount = (dispatchSize + k_MaxDispatchCount - 1) / k_MaxDispatchCount;
            for (var i = 0; i < dispatchCount - 1; ++i)
            {
                cs.SetInt("_Offset", (int)(i * k_MaxDispatchCount));
                cs.Dispatch(kernel, (int)k_MaxDispatchCount, 1, 1);
            }
            
            cs.SetInt("_Offset", (int)((dispatchCount - 1) * k_MaxDispatchCount));
            cs.Dispatch(kernel, (int)(dispatchSize % k_MaxDispatchCount), 1, 1);
        }


        void NormalizeLatLong(ComputeBuffer latLongGather, RenderTexture latLong)
        {
            var material = kLatLongNormMaterial;
            material.SetVector("_LLOutputSize", new Vector2(latLong.width, latLong.height));
            material.SetBuffer("_LatLong", latLongGather);
            Graphics.Blit(null, latLong, material, 0);
        }

        ComputeBuffer AverageLatLong(Texture latLong)
        {
            int bufferStride = sizeof(uint) << 2;
            var latLongAverage = new ComputeBuffer(1, bufferStride, ComputeBufferType.Default);
            latLongAverage.SetData(new int[1 << 2]);

            var cs = kLatLongAverageComputeShader;
            int kernel = cs.FindKernel("KLatLongAverage");
            cs.SetBuffer(kernel, "_AverageCol", latLongAverage);
            cs.SetTexture(kernel, "_LatLong", latLong);
            cs.SetVector("_TextureSizes", new Vector4(latLong.width, latLong.height, 1f, 1f));

            cs.Dispatch(kernel, Mathf.CeilToInt(latLong.width / 32f), Mathf.CeilToInt(latLong.height / 32f), 1);

            return latLongAverage;
        }

        void DelightingArray(RenderTexture target, ComputeBuffer latLongArray, ComputeBuffer averageCol, int LLwidth, int LLheight)
        {
            var material = kLightRemFromLLArrayMaterial;

            material.SetBuffer("_LatLongArray", latLongArray);
            material.SetBuffer("_AverageColor", averageCol);
            material.SetVector("_LLOutputSize", new Vector2(LLwidth, LLheight));

            material.SetTexture("_BaseText", baseTexture);
            material.SetTexture("_AO", m_AOCorrected);
            material.SetTexture("_NM", normalsTexture);
            material.SetFloat("_Blur", vm.smoothNormals);
            material.SetFloat("_ForceLocalDL", vm.forceLocalDelighting);
            material.SetInt("_Width", baseTexture.width);
            material.SetInt("_Height", baseTexture.height);
            material.SetInt("_SwitchAxes", vm.switchYZaxes ? 1 : 0);

            if (maskTexture != null)
            {
                material.SetTexture("_Mask", maskTexture);
                material.SetInt("_ValidMask", 1);
            }
            else
            {
                material.SetInt("_ValidMask", 0);
            }

            if (positionTexture != null)
            {
                material.SetTexture("_Position", positionTexture);
                material.SetInt("_ValidPosition", 1);
            }
            else
            {
                material.SetInt("_ValidPosition", 0);
            }

            Graphics.Blit(null, target, material, 0);
        }


        ComputeBuffer GatherLUTArray(bool mode, int outWidth, int outHeight)
        {
            int slices = 4681;

            int bufferSize = outWidth * outHeight * slices;
            int bufferStride = sizeof(uint) * 4;

            var LUT = new ComputeBuffer(bufferSize, bufferStride);
            LUT.SetData(new int[bufferSize * 4]);

            var cs = kLUTGatherArrayComputeShader;
            int kernel = cs.FindKernel("KLUTArrayGather");
            cs.SetBuffer(kernel, "_LUT", LUT);
            cs.SetTexture(kernel, "_SourceBase", m_Result);
            cs.SetTexture(kernel, "_SourceNM", normalsTexture);
            cs.SetTexture(kernel, "_SourceBNM", bentNormalsTexture);
            cs.SetTexture(kernel, "_SourceAO", m_AOCorrected);
            cs.SetVector("_TextureSizes", new Vector4(baseTexture.width, baseTexture.height, outWidth, outHeight));
            cs.SetBool("_Switch", vm.switchYZaxes);
            cs.SetBool("_Mode", mode);



            if (maskTexture != null)
            {
                cs.SetTexture(kernel, "_SourceMask", maskTexture);
                cs.SetBool("_ValidMask", true);
            }
            else
            {
                cs.SetBool("_ValidMask", false);
            }


            if (positionTexture != null)
            {
                cs.SetTexture(kernel, "_SourcePos", positionTexture);
                cs.SetBool("_ValidPosition", true);
            }
            else
            {
                cs.SetBool("_ValidPosition", false);
            }


            cs.Dispatch(kernel, Mathf.CeilToInt(baseTexture.width / 32f), Mathf.CeilToInt(baseTexture.height / 32f), 1);

            return LUT;
        }

        void NormalizeLUT(ComputeBuffer LutBuffer, RenderTexture resultLut)
        {
            var material = kNormLutMaterial;
            material.SetVector("_LutOutputSize", new Vector2(resultLut.width, resultLut.height));
            material.SetBuffer("_LutBuffer", LutBuffer);
#if UNITY_2018_1_OR_NEWER
            material.EnableKeyword("LINEAR_OUTPUT");
#else
            material.DisableKeyword("LINEAR_OUTPUT");
#endif
            Graphics.Blit(null, resultLut, material, 0);
        }

        void ApplyLUTArray(RenderTexture color, ComputeBuffer LUTArray, ComputeBuffer latLongAverage, int LutWidth, int LutHeight, int gridRes)
        {
            var material = kApplyLUTArrayMaterial;
            var tempRt = RenderTexture.GetTemporary(color.width, color.height, 0, RenderTextureFormat.ARGBFloat);

            material.SetVector("_LutOutputSize", new Vector2(LutWidth, LutHeight));
            material.SetBuffer("_AverageColor", latLongAverage);
            material.SetBuffer("_LUTArray", LUTArray);
            material.SetTexture("_BaseText", color);
            material.SetTexture("_NM", normalsTexture);
            material.SetTexture("_BNM", bentNormalsTexture);
            material.SetTexture("_AO", m_AOCorrected);
            material.SetFloat("_ForceLocalDL", vm.forceLocalDelighting);


            if (maskTexture != null)
            {
                material.SetTexture("_Mask", maskTexture);
                material.SetInt("_ValidMask", 1);
            }
            else
            {
                material.SetInt("_ValidMask", 0);
            }


            if (positionTexture != null)
            {
                material.SetTexture("_Position", positionTexture);
                material.SetInt("_ValidPosition", 1);
            }
            else
            {
                material.SetInt("_ValidPosition", 0);
            }

            Graphics.Blit(color, tempRt, material, 0);
            Graphics.Blit(tempRt, color);
            RenderTexture.active = tempRt;
            GL.Clear(true, true, Color.clear);

            RenderTexture.ReleaseTemporary(tempRt);
        }

        void ColorCorrection(RenderTexture target, ComputeBuffer latLongArray, ComputeBuffer averageCol, int LLwidth, int LLheight)
        {
            var material = kColorCorrectionMaterial;


            material.SetTexture("_BaseText", baseTexture);
            material.SetTexture("_colorText", m_Result);
            material.SetTexture("_latLong", vm.latLongA);
            material.SetBuffer("_AverageColor", averageCol);
            material.SetTexture("_SourceNM", normalsTexture);
            material.SetFloat("_ShowDir", 1);
            material.SetVector("_SafetyZoneParams", safetyZoneParams);
            material.SetInt("_UseSaftyZone", vm.overrideReferenceZone ? 1 : 0);
            material.SetFloat("_RemoveHighlights", vm.removeHighlights);
            material.SetFloat("_RemoveDarkNoise", vm.removeDarkNoise);

            Graphics.Blit(null, target, material, 0);
        }










































    }
}
