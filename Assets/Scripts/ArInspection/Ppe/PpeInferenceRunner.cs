using System;
using Unity.Collections;
using Unity.InferenceEngine;
using UnityEngine;

namespace CoalMineVR.ArInspection.Ppe
{
    /// <summary>Isolates Unity.InferenceEngine model loading, worker execution, readback, and disposal.</summary>
    public sealed class PpeInferenceRunner : IDisposable
    {
        private const int MaxConsecutiveFailures = 3;
        private const float MaxInFlightSeconds = 3.0f;

        private Model runtimeModel;
        private Worker worker;
        private Tensor<float> inputTensor;
        private Tensor<float> pendingOutputTensor;
        private float[] outputBuffer;
        private int outputDim1;
        private int outputDim2;
        private int expectedClassCount;
        private int inputSize;

        private bool inFlight;
        private float scheduleStartRealtime;
        private BackendType activeBackend = BackendType.GPUCompute;
        private int consecutiveFailures;
        private double totalMs;
        private int completedRuns;

        public bool IsReady => worker != null && inputTensor != null;
        public bool IsInFlight => inFlight;
        public bool HasClassMismatchError { get; private set; }
        public string LastError { get; private set; }
        public BackendType ActiveBackend => activeBackend;
        public bool TooManyFailures => consecutiveFailures >= MaxConsecutiveFailures;
        public float AverageInferenceMs => completedRuns > 0 ? (float)(totalMs / completedRuns) : 0f;
        public int CompletedRuns => completedRuns;

        public static bool HasModelAsset(string modelResourcePath)
        {
            string resPath = string.IsNullOrEmpty(modelResourcePath) ? "PpeModel/ppe_model" : modelResourcePath;
            try
            {
                return Resources.Load<ModelAsset>(resPath) != null;
            }
            catch
            {
                return false;
            }
        }

        public bool Initialize(string modelResourcePath, int modelInputSize, int classCount, bool preferGpu = true)
        {
            Dispose();
            HasClassMismatchError = false;
            LastError = null;
            consecutiveFailures = 0;
            completedRuns = 0;
            totalMs = 0.0;

            if (modelInputSize <= 0 || classCount <= 0)
            {
                LastError = "Invalid inputSize or classCount for PPE model.";
                return false;
            }

            inputSize = modelInputSize;
            expectedClassCount = classCount;

            string resPath = string.IsNullOrEmpty(modelResourcePath) ? "PpeModel/ppe_model" : modelResourcePath;
            ModelAsset asset;
            try
            {
                asset = Resources.Load<ModelAsset>(resPath);
            }
            catch (Exception ex)
            {
                LastError = "Failed loading ModelAsset '" + resPath + "': " + ex.Message;
                return false;
            }

            if (asset == null)
            {
                LastError = "PPE model asset missing at Resources/" + resPath;
                return false;
            }

            try
            {
                runtimeModel = ModelLoader.Load(asset);
            }
            catch (Exception ex)
            {
                LastError = "ModelLoader.Load failed: " + ex.Message;
                return false;
            }

            if (runtimeModel == null || runtimeModel.inputs.Count == 0 || runtimeModel.outputs.Count == 0)
            {
                LastError = "Loaded PPE model has invalid inputs or outputs.";
                return false;
            }

            inputTensor = new Tensor<float>(new TensorShape(1, 3, inputSize, inputSize), false);

            if (preferGpu)
            {
                try
                {
                    worker = new Worker(runtimeModel, BackendType.GPUCompute);
                    activeBackend = BackendType.GPUCompute;
                    return true;
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[PPE] GPUCompute worker creation failed, falling back to CPU: " + ex.Message);
                    worker?.Dispose();
                    worker = null;
                }
            }

            try
            {
                worker = new Worker(runtimeModel, BackendType.CPU);
                activeBackend = BackendType.CPU;
                return true;
            }
            catch (Exception ex)
            {
                LastError = "Failed creating CPU inference worker: " + ex.Message;
                Dispose();
                return false;
            }
        }

        public bool TryBeginInference(NativeArray<float> nchwInput)
        {
            if (!IsReady || inFlight || TooManyFailures || HasClassMismatchError)
                return false;

            try
            {
                scheduleStartRealtime = Time.realtimeSinceStartup;
                inputTensor.Upload(nchwInput);
                worker.Schedule(inputTensor);
                pendingOutputTensor = worker.PeekOutput() as Tensor<float>;

                if (pendingOutputTensor == null)
                    throw new InvalidOperationException("Model PeekOutput() was null or not Tensor<float>.");

                TensorShape shape = pendingOutputTensor.shape;
                if (shape.rank != 3 || shape[0] != 1)
                {
                    HasClassMismatchError = true;
                    LastError = "Unexpected model output shape " + shape + ".";
                    return false;
                }

                int expectedChannels = 4 + expectedClassCount;
                if (shape[1] != expectedChannels && shape[2] != expectedChannels)
                {
                    HasClassMismatchError = true;
                    LastError = "Model channels mismatch: expected " + expectedChannels + " (4+" + expectedClassCount + "), got " + shape + ".";
                    return false;
                }

                outputDim1 = shape[1];
                outputDim2 = shape[2];
                int len = shape.length;
                if (outputBuffer == null || outputBuffer.Length != len)
                    outputBuffer = new float[len];

                pendingOutputTensor.ReadbackRequest();
                inFlight = true;
                return true;
            }
            catch (Exception ex)
            {
                HandleRuntimeFailure("Inference schedule failed: " + ex.Message);
                return false;
            }
        }

        public bool TryCollectResult(out float[] data, out int dim1, out int dim2, out float inferenceMs)
        {
            data = null;
            dim1 = 0;
            dim2 = 0;
            inferenceMs = 0f;

            if (!inFlight || pendingOutputTensor == null)
                return false;

            try
            {
                if (!pendingOutputTensor.IsReadbackRequestDone())
                {
                    if (Time.realtimeSinceStartup - scheduleStartRealtime > MaxInFlightSeconds)
                    {
                        HandleRuntimeFailure("Inference readback timed out.");
                        return false;
                    }
                    return false;
                }

                int count = pendingOutputTensor.shape.length;
                if (outputBuffer == null || outputBuffer.Length < count)
                    outputBuffer = new float[count];

                if (pendingOutputTensor.backendType == BackendType.CPU)
                {
                    pendingOutputTensor.AsReadOnlySpan().CopyTo(outputBuffer);
                }
                else
                {
                    NativeArray<float> nativeOut = pendingOutputTensor.DownloadToNativeArray();
                    try
                    {
                        NativeArray<float>.Copy(nativeOut, 0, outputBuffer, 0, count);
                    }
                    finally
                    {
                        if (nativeOut.IsCreated) nativeOut.Dispose();
                    }
                }

                if (!IsOutputSane(outputBuffer, count))
                {
                    HandleRuntimeFailure("Inference returned invalid or empty output.");
                    return false;
                }

                inferenceMs = Mathf.Max(0f, (Time.realtimeSinceStartup - scheduleStartRealtime) * 1000f);
                totalMs += inferenceMs;
                completedRuns++;
                consecutiveFailures = 0;

                inFlight = false;
                pendingOutputTensor = null;

                data = outputBuffer;
                dim1 = outputDim1;
                dim2 = outputDim2;
                return true;
            }
            catch (Exception ex)
            {
                HandleRuntimeFailure("Inference readback failed: " + ex.Message);
                return false;
            }
        }

        /// <summary>
        /// Synchronous helper strictly for Unity Editor parity verification tests on CPU backend.
        /// </summary>
        public bool TryRunSynchronousEditor(NativeArray<float> nchwInput, out float[] data, out int dim1, out int dim2)
        {
            data = null;
            dim1 = 0;
            dim2 = 0;
            if (!IsReady) return false;

            try
            {
                inputTensor.Upload(nchwInput);
                worker.Schedule(inputTensor);
                Tensor<float> outTensor = worker.PeekOutput() as Tensor<float>;
                if (outTensor == null) return false;

                outTensor.CompleteAllPendingOperations();
                TensorShape shape = outTensor.shape;
                if (shape.rank != 3 || shape[0] != 1) return false;

                int len = shape.length;
                if (outputBuffer == null || outputBuffer.Length != len)
                    outputBuffer = new float[len];

                if (outTensor.backendType == BackendType.CPU)
                    outTensor.AsReadOnlySpan().CopyTo(outputBuffer);
                else
                {
                    NativeArray<float> nativeOut = outTensor.DownloadToNativeArray();
                    try
                    {
                        NativeArray<float>.Copy(nativeOut, 0, outputBuffer, 0, len);
                    }
                    finally
                    {
                        if (nativeOut.IsCreated) nativeOut.Dispose();
                    }
                }

                data = outputBuffer;
                dim1 = shape[1];
                dim2 = shape[2];
                return true;
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                return false;
            }
        }

        private static bool IsOutputSane(float[] data, int count)
        {
            if (data == null || count <= 0) return false;
            if (count > data.Length) count = data.Length;
            bool anySignal = false;
            for (int i = 0; i < count; i++)
            {
                float v = data[i];
                if (float.IsNaN(v) || float.IsInfinity(v))
                    return false;
                if (Math.Abs(v) > 1e-6f)
                    anySignal = true;
            }
            return anySignal;
        }

        private void HandleRuntimeFailure(string reason)
        {
            inFlight = false;
            pendingOutputTensor = null;
            consecutiveFailures++;
            LastError = reason;
            Debug.LogWarning("[PPE] " + reason);

            if (activeBackend == BackendType.GPUCompute && runtimeModel != null)
            {
                Debug.LogWarning("[PPE] Switching worker permanently to CPU backend after GPU failure.");
                try
                {
                    worker?.Dispose();
                    worker = new Worker(runtimeModel, BackendType.CPU);
                    activeBackend = BackendType.CPU;
                }
                catch (Exception cpuEx)
                {
                    LastError = "CPU fallback failed: " + cpuEx.Message;
                    worker = null;
                    consecutiveFailures = MaxConsecutiveFailures;
                }
            }
        }

        public static bool ProbeModelAsset(string modelResourcePath, out string infoLine, out int outputChannels, out string error)
        {
            infoLine = string.Empty;
            outputChannels = -1;
            error = null;

            ModelAsset asset = Resources.Load<ModelAsset>(modelResourcePath);
            if (asset == null)
            {
                error = "ModelAsset not found at Resources/" + modelResourcePath;
                return false;
            }

            try
            {
                Model m = ModelLoader.Load(asset);
                if (m == null || m.inputs.Count == 0 || m.outputs.Count == 0)
                {
                    error = "Model has missing inputs or outputs.";
                    return false;
                }

                Model.Input inp = m.inputs[0];
                Model.Output outp = m.outputs[0];

                using (Worker probeWorker = new Worker(m, BackendType.CPU))
                {
                    TensorShape inShape = inp.shape.IsStatic() ? inp.shape.ToTensorShape() : new TensorShape(1, 3, 640, 640);
                    using (Tensor<float> dummy = new Tensor<float>(inShape, true))
                    {
                        probeWorker.Schedule(dummy);
                        Tensor outT = probeWorker.PeekOutput();
                        outT.CompleteAllPendingOperations();
                        TensorShape outShape = outT.shape;
                        infoLine = "Input '" + inp.name + "' " + inShape + " -> Output '" + outp.name + "' " + outShape;
                        if (outShape.rank == 3 && outShape[0] == 1)
                            outputChannels = Mathf.Min(outShape[1], outShape[2]);
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                error = "ModelLoader/Worker probe threw: " + ex.Message;
                return false;
            }
        }

        public void Dispose()
        {
            inFlight = false;
            pendingOutputTensor = null;

            if (worker != null)
            {
                worker.Dispose();
                worker = null;
            }
            if (inputTensor != null)
            {
                inputTensor.Dispose();
                inputTensor = null;
            }
            runtimeModel = null;
        }
    }
}
