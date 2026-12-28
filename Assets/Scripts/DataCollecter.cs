using System.Collections.Generic;
using System.IO;
using TMPro;
using Unity.Profiling;
using UnityEngine;

[System.Serializable]
public class CollectedData
{
    // Rendimiento global (Release + Dev)
    public List<float> frameTimeMs = new List<float>();
    public List<float> fps = new List<float>();
    public List<float> gpuTimeMs = new List<float>(); // Requiere "Frame Timing Stats" en Player Settings

    // Pipeline y CPU (solo Development Build)
    public List<long> drawCalls = new List<long>();
    public List<long> batches = new List<long>();
    public List<long> setPassCalls = new List<long>();
    public List<long> triangles = new List<long>();
    public List<float> mainThreadMs = new List<float>();
    public List<float> renderThreadMs = new List<float>();

    // Memoria en bytes (solo Development Build)
    public List<long> totalUsedMemory = new List<long>();
    public List<long> textureMemory = new List<long>();
    public List<long> meshMemory = new List<long>();
}

[System.Serializable]
public class SessionData
{
    public bool developmentBuild;
    public CollectedData collectedData = new CollectedData();
}

public class DataCollecter : MonoBehaviour
{
    public static DataCollecter Instance { get; private set; }

    public TextMeshProUGUI fpsText;
    public TextMeshProUGUI timeText;
    public float pollingTime = 0.1f;

    private float _realTime;
    private bool _updateClock;
    private float _smoothedDeltaTime = 0.0f;
    private readonly FrameTiming[] _frameTimings = new FrameTiming[1];

    // Capacidad pre-asignada para evitar redimensionamientos (GC) durante los 30s de prueba
    public List<float> frameTimeMsList = new List<float>(4000);
    public List<float> fpsList = new List<float>(4000);
    public List<float> gpuTimeMsList = new List<float>(4000);

    public List<long> drawCallsList = new List<long>(400);
    public List<long> batchesList = new List<long>(400);
    public List<long> setPassCallsList = new List<long>(400);
    public List<long> trianglesList = new List<long>(400);
    public List<float> mainThreadMsList = new List<float>(400);
    public List<float> renderThreadMsList = new List<float>(400);
    public List<long> totalUsedMemoryList = new List<long>(400);
    public List<long> textureMemoryList = new List<long>(400);
    public List<long> meshMemoryList = new List<long>(400);

    private ProfilerRecorder _drawCallsRecorder;
    private ProfilerRecorder _batchesRecorder;
    private ProfilerRecorder _setPassCallsRecorder;
    private ProfilerRecorder _trianglesRecorder;
    private ProfilerRecorder _mainThreadRecorder;
    private ProfilerRecorder _renderThreadRecorder;
    private ProfilerRecorder _totalUsedMemoryRecorder;
    private ProfilerRecorder _textureMemoryRecorder;
    private ProfilerRecorder _meshMemoryRecorder;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    private void OnEnable()
    {
        if (!Debug.isDebugBuild) return;

        _drawCallsRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
        _batchesRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count");
        _setPassCallsRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
        _trianglesRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
        _mainThreadRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread", 1);
        _renderThreadRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Render Thread", 1);
        _totalUsedMemoryRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "Total Used Memory");
        _textureMemoryRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "Texture Memory");
        _meshMemoryRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "Mesh Memory");
    }

    private void OnDisable()
    {
        if (!Debug.isDebugBuild) return;

        _drawCallsRecorder.Dispose();
        _batchesRecorder.Dispose();
        _setPassCallsRecorder.Dispose();
        _trianglesRecorder.Dispose();
        _mainThreadRecorder.Dispose();
        _renderThreadRecorder.Dispose();
        _totalUsedMemoryRecorder.Dispose();
        _textureMemoryRecorder.Dispose();
        _meshMemoryRecorder.Dispose();
    }

    private void Update()
    {
        float rawDelta = Time.unscaledDeltaTime;
        _smoothedDeltaTime += (rawDelta - _smoothedDeltaTime) * 0.1f;
        float displayFps = _smoothedDeltaTime > 0f ? 1.0f / _smoothedDeltaTime : 0f;

        if (fpsText != null)
            fpsText.text = $"FPS: {Mathf.RoundToInt(displayFps)}";

        if (_updateClock)
        {
            // Registro exacto por fotograma
            float rawFrameTimeMs = rawDelta * 1000f;
            frameTimeMsList.Add(rawFrameTimeMs);
            fpsList.Add(rawDelta > 0f ? 1.0f / rawDelta : 0f);

            // GPU Frame Time (requiere "Frame Timing Stats" activado en Player Settings)
            FrameTimingManager.CaptureFrameTimings();
            if (FrameTimingManager.GetLatestTimings(1, _frameTimings) > 0 && _frameTimings[0].gpuFrameTime > 0.0)
            {
                gpuTimeMsList.Add((float)_frameTimings[0].gpuFrameTime);
            }

            _realTime += rawDelta;
            if (timeText != null)
                timeText.text = "Time: " + Mathf.RoundToInt(_realTime) + "s";
        }
    }

    public void StartClock()
    {
        ClearData();
        _realTime = 0f;
        _updateClock = true;

        if (Debug.isDebugBuild)
        {
            CancelInvoke(nameof(SampleProfilerMetrics));
            InvokeRepeating(nameof(SampleProfilerMetrics), 0f, pollingTime);
        }
    }

    public void StopClock()
    {
        _updateClock = false;
        _realTime = 0f;
        CancelInvoke(nameof(SampleProfilerMetrics));
    }

    public void ClearData()
    {
        frameTimeMsList.Clear();
        fpsList.Clear();
        gpuTimeMsList.Clear();
        drawCallsList.Clear();
        batchesList.Clear();
        setPassCallsList.Clear();
        trianglesList.Clear();
        mainThreadMsList.Clear();
        renderThreadMsList.Clear();
        totalUsedMemoryList.Clear();
        textureMemoryList.Clear();
        meshMemoryList.Clear();
    }

    private void SampleProfilerMetrics()
    {
        if (_drawCallsRecorder.Valid) drawCallsList.Add(_drawCallsRecorder.LastValue);
        if (_batchesRecorder.Valid) batchesList.Add(_batchesRecorder.LastValue);
        if (_setPassCallsRecorder.Valid) setPassCallsList.Add(_setPassCallsRecorder.LastValue);
        if (_trianglesRecorder.Valid) trianglesList.Add(_trianglesRecorder.LastValue);
        if (_mainThreadRecorder.Valid) mainThreadMsList.Add(_mainThreadRecorder.LastValue * 1e-6f);
        if (_renderThreadRecorder.Valid) renderThreadMsList.Add(_renderThreadRecorder.LastValue * 1e-6f);
        if (_totalUsedMemoryRecorder.Valid) totalUsedMemoryList.Add(_totalUsedMemoryRecorder.LastValue);
        if (_textureMemoryRecorder.Valid) textureMemoryList.Add(_textureMemoryRecorder.LastValue);
        if (_meshMemoryRecorder.Valid) meshMemoryList.Add(_meshMemoryRecorder.LastValue);
    }

    public SessionData BuildSessionData()
    {
        return new SessionData
        {
            developmentBuild = Debug.isDebugBuild,
            collectedData = new CollectedData
            {
                frameTimeMs = frameTimeMsList,
                fps = fpsList,
                gpuTimeMs = gpuTimeMsList,
                drawCalls = drawCallsList,
                batches = batchesList,
                setPassCalls = setPassCallsList,
                triangles = trianglesList,
                mainThreadMs = mainThreadMsList,
                renderThreadMs = renderThreadMsList,
                totalUsedMemory = totalUsedMemoryList,
                textureMemory = textureMemoryList,
                meshMemory = meshMemoryList
            }
        };
    }

    public string SaveToJsonFile(string filePath)
    {
        string json = JsonUtility.ToJson(BuildSessionData(), true);
        File.WriteAllText(filePath, json);
        return json;
    }
}
