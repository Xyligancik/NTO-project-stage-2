using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Profiling;

/// <summary>Educational radiation-flow simulator. All values are illustrative, not dosimetry-grade.</summary>
public class RadiationSimulationController : MonoBehaviour
{
    public enum BeamMode { Directed, Cone, SingleRay }
    public enum Scenario { FreePath, Attenuation, MagneticField }
    public enum BarrierMode { None, Absorber, Reflector, Moderator }

    [Header("Source")]
    [Range(2, 100)] public int emissionRate = 28;
    [Range(2f, 18f)] public float particleSpeed = 8f;
    [Range(0.1f, 2f)] public float particleEnergy = 1f;
    public BeamMode beamMode = BeamMode.Cone;
    [Header("Physics")]
    public Vector3 magneticField = new Vector3(0, 0, 1);
    [Range(0f, 2f)] public float fieldStrength = 0.8f;
    [Range(-1f, 1f)] public float charge = 0.45f;
    [Header("Simulation")]
    public Scenario scenario = Scenario.FreePath;
    public BarrierMode barrierMode = BarrierMode.None;
    public bool simulationRunning = true;
    public bool showField = true;
    public bool showTrails = true;

    private readonly List<RadiationParticle> particles = new List<RadiationParticle>();
    private Transform particleRoot;
    private Material particleMat, sourceMat, detectorMat, barrierMat, floorMat, fieldMat, accentMat;
    private GameObject detectorObject, barrierObject, fieldObject, sourceObject;
    private float spawnClock, elapsed, measuredDose, fps = 60f;
    private int emitted, absorbed, reflected, detected;
    private Camera sceneCamera;
    private GUIStyle panelStyle, titleStyle, headingStyle, labelStyle, mutedStyle, buttonStyle, activeButtonStyle;
    private bool guiReady;
    private Vector2 uiScroll;
    private const int CollisionLayer = 8;

    public bool IsRunning => simulationRunning;
    public bool TrailsEnabled => showTrails;
    public int ActiveParticles => particles.Count;
    public int Emitted => emitted;
    public int Detected => detected;
    public int Absorbed => absorbed;
    public int Reflected => reflected;
    public float Dose => measuredDose;

    private void Start()
    {
        foreach (Shooter shooter in FindObjectsOfType<Shooter>()) shooter.enabled = false;
        foreach (Canvas canvas in FindObjectsOfType<Canvas>()) canvas.enabled = false;
        CreateMaterials();
        CreateWorld();
        SetupCamera();
        ApplyScenario(Scenario.FreePath);
    }

    private void Update()
    {
        float dt = Mathf.Max(Time.unscaledDeltaTime, 0.0001f);
        fps = Mathf.Lerp(fps, 1f / dt, 0.08f);
        if (!simulationRunning) return;
        elapsed += Time.deltaTime;
        spawnClock += Time.deltaTime;
        float interval = 1f / Mathf.Max(1, emissionRate);
        int safety = 0;
        while (spawnClock >= interval && safety++ < 12)
        {
            spawnClock -= interval;
            SpawnParticle();
        }
    }

    private Material MakeMat(Color color, bool emission = false, bool transparent = false)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");
        Material mat = new Material(shader);
        mat.color = color;
        if (emission && mat.HasProperty("_EmissionColor"))
        {
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", color * 1.8f);
        }
        if (transparent)
        {
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Mode", 3f);
            mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            mat.SetInt("_ZWrite", 0);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = 3000;
        }
        return mat;
    }

    private void CreateMaterials()
    {
        particleMat = MakeMat(new Color(1f, 0.48f, 0.12f), true);
        sourceMat = MakeMat(new Color(0.12f, 0.82f, 1f), true);
        detectorMat = MakeMat(new Color(0.18f, 1f, 0.56f), true, true);
        barrierMat = MakeMat(new Color(1f, 0.58f, 0.16f), true);
        floorMat = MakeMat(new Color(0.055f, 0.085f, 0.13f));
        fieldMat = MakeMat(new Color(0.18f, 0.48f, 1f, 0.12f), true, true);
        accentMat = MakeMat(new Color(0.12f, 0.78f, 0.92f), true);
    }

    private GameObject Primitive(string name, PrimitiveType type, Vector3 position, Vector3 scale, Material material, Transform parent = null)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        go.name = name;
        go.transform.position = position;
        go.transform.localScale = scale;
        if (parent != null) go.transform.SetParent(parent, true);
        Renderer renderer = go.GetComponent<Renderer>();
        if (renderer != null) renderer.sharedMaterial = material;
        return go;
    }

    private void CreateWorld()
    {
        particleRoot = new GameObject("SIM | Active particles").transform;
        Primitive("Simulation platform", PrimitiveType.Cube, new Vector3(0, -0.22f, 0), new Vector3(14.5f, 0.38f, 5.4f), floorMat);
        Material gridMat = MakeMat(new Color(0.12f, 0.2f, 0.27f));
        for (int x = -7; x <= 7; x++)
            Primitive("Platform grid", PrimitiveType.Cube, new Vector3(x, -0.018f, 0), new Vector3(0.012f, 0.012f, 5.2f), gridMat);
        for (int z = -2; z <= 2; z++)
            Primitive("Platform grid", PrimitiveType.Cube, new Vector3(0, -0.017f, z), new Vector3(14.2f, 0.012f, 0.012f), gridMat);

        // Source assembly
        sourceObject = Primitive("Radiation source housing", PrimitiveType.Cylinder, new Vector3(-5.95f, 0.65f, 0), new Vector3(0.72f, 1.15f, 0.72f), sourceMat);
        sourceObject.transform.rotation = Quaternion.Euler(0, 0, 90);
        Primitive("Source aperture", PrimitiveType.Cylinder, new Vector3(-5.48f, 0.65f, 0), new Vector3(0.34f, 0.48f, 0.48f), accentMat).transform.rotation = Quaternion.Euler(0, 0, 90);
        Primitive("Source base", PrimitiveType.Cube, new Vector3(-5.95f, 0.12f, 0), new Vector3(1.45f, 0.22f, 1.2f), floorMat);

        // Detector
        detectorObject = Primitive("Spherical dosimeter", PrimitiveType.Sphere, new Vector3(5.65f, 0.95f, 0), Vector3.one * 1.05f, detectorMat);
        detectorObject.layer = CollisionLayer;
        Collider detectorCollider = detectorObject.GetComponent<Collider>();
        detectorCollider.isTrigger = true;
        Primitive("Dosimeter core", PrimitiveType.Sphere, new Vector3(5.65f, 0.95f, 0), Vector3.one * 0.38f, accentMat);
        Primitive("Dosimeter stand", PrimitiveType.Cylinder, new Vector3(5.65f, 0.25f, 0), new Vector3(0.55f, 0.18f, 0.55f), floorMat);

        // Interchangeable barrier
        barrierObject = Primitive("Interchangeable barrier", PrimitiveType.Cube, new Vector3(0, 0.9f, 0), new Vector3(0.3f, 1.65f, 2.45f), barrierMat);
        barrierObject.layer = CollisionLayer;
        barrierObject.GetComponent<Collider>().isTrigger = true;
        Primitive("Barrier foot", PrimitiveType.Cube, new Vector3(0, 0.12f, 0), new Vector3(0.8f, 0.2f, 2.7f), floorMat);

        fieldObject = Primitive("Magnetic field volume", PrimitiveType.Cube, new Vector3(0, 1f, 0), new Vector3(3.4f, 2.8f, 2.8f), fieldMat);
        Destroy(fieldObject.GetComponent<Collider>());
        fieldObject.SetActive(false);

        // Soft visual framing
        Primitive("Rear frame", PrimitiveType.Cube, new Vector3(0, 2.65f, 2.55f), new Vector3(13.6f, 0.07f, 0.07f), accentMat);
        Primitive("Front frame", PrimitiveType.Cube, new Vector3(0, 0.02f, 2.55f), new Vector3(13.6f, 0.07f, 0.07f), accentMat);
    }

    private void SetupCamera()
    {
        sceneCamera = Camera.main;
        if (sceneCamera == null)
        {
            GameObject cameraGo = new GameObject("Main Camera");
            cameraGo.tag = "MainCamera";
            sceneCamera = cameraGo.AddComponent<Camera>();
        }
        sceneCamera.transform.position = new Vector3(0, 8.3f, -15.8f);
        sceneCamera.transform.LookAt(new Vector3(0, 0.85f, 0));
        sceneCamera.fieldOfView = 48f;
        sceneCamera.clearFlags = CameraClearFlags.SolidColor;
        sceneCamera.backgroundColor = new Color(0.018f, 0.035f, 0.065f);
    }

    private void SpawnParticle()
    {
        if (particles.Count >= 650) return;
        Vector3 start = new Vector3(-5.35f, 0.72f, Random.Range(-0.06f, 0.06f));
        Vector3 direction = Vector3.right;
        if (beamMode == BeamMode.Cone)
            direction = Quaternion.Euler(Random.Range(-13f, 13f), Random.Range(-11f, 11f), 0) * direction;
        else if (beamMode == BeamMode.Directed)
            direction = Quaternion.Euler(Random.Range(-2.2f, 2.2f), Random.Range(-2.2f, 2.2f), 0) * direction;
        GameObject particle = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        particle.name = "Radiation particle";
        particle.transform.SetParent(particleRoot, true);
        particle.transform.position = start;
        particle.transform.localScale = Vector3.one * 0.075f;
        particle.GetComponent<Renderer>().sharedMaterial = particleMat;
        Destroy(particle.GetComponent<Collider>());
        RadiationParticle behaviour = particle.AddComponent<RadiationParticle>();
        behaviour.Initialize(this, direction * particleSpeed, particleEnergy, charge, showTrails);
        particles.Add(behaviour);
        emitted++;
    }

    public void RemoveParticle(RadiationParticle particle) { if (particle != null) particles.Remove(particle); }
    public void RegisterDetected(float energy) { detected++; measuredDose += energy; }
    public void RegisterAbsorbed() { absorbed++; }
    public void RegisterReflected() { reflected++; }

    public Vector3 FieldAt(Vector3 position)
    {
        bool inside = scenario == Scenario.MagneticField && Mathf.Abs(position.x) < 1.7f && Mathf.Abs(position.y - 1f) < 1.5f && Mathf.Abs(position.z) < 1.45f;
        return inside ? magneticField.normalized * fieldStrength : Vector3.zero;
    }

    public bool TryInteract(Vector3 point, Vector3 normal, ref Vector3 velocity, ref float energy, ref float age)
    {
        if (Vector3.Distance(point, detectorObject.transform.position) < 0.68f)
        {
            RegisterDetected(energy);
            return true;
        }
        if (barrierMode == BarrierMode.None || Mathf.Abs(point.x) > 0.25f || Mathf.Abs(point.y - 0.9f) > 0.95f || Mathf.Abs(point.z) > 1.35f)
            return false;
        if (barrierMode == BarrierMode.Absorber)
        {
            RegisterAbsorbed();
            return true;
        }
        if (barrierMode == BarrierMode.Reflector)
        {
            velocity = Vector3.Reflect(velocity, normal) * 0.92f;
            RegisterReflected();
            age += 0.12f;
        }
        else if (barrierMode == BarrierMode.Moderator)
        {
            velocity *= 0.48f;
            energy *= 0.68f;
            age += 0.15f;
        }
        return false;
    }

    public void ApplyScenario(Scenario value)
    {
        scenario = value;
        ResetCountersAndParticles();
        if (scenario == Scenario.FreePath)
        {
            barrierMode = BarrierMode.None;
            beamMode = BeamMode.Directed;
            fieldStrength = 0f;
        }
        else if (scenario == Scenario.Attenuation)
        {
            barrierMode = BarrierMode.Absorber;
            beamMode = BeamMode.Cone;
            fieldStrength = 0f;
        }
        else
        {
            barrierMode = BarrierMode.None;
            beamMode = BeamMode.Directed;
            fieldStrength = 0.9f;
        }
        UpdateBarrierVisual();
        if (fieldObject != null) fieldObject.SetActive(showField && scenario == Scenario.MagneticField);
    }

    private void ResetCountersAndParticles()
    {
        foreach (RadiationParticle particle in particles.ToArray())
            if (particle != null) Destroy(particle.gameObject);
        particles.Clear();
        emitted = absorbed = reflected = detected = 0;
        measuredDose = elapsed = spawnClock = 0f;
    }

    private void UpdateBarrierVisual()
    {
        if (barrierObject == null) return;
        bool active = barrierMode != BarrierMode.None;
        barrierObject.SetActive(active);
        if (!active) return;
        Color c = barrierMode == BarrierMode.Absorber ? new Color(1f, 0.28f, 0.22f) :
                  barrierMode == BarrierMode.Reflector ? new Color(0.25f, 0.72f, 1f) : new Color(0.3f, 1f, 0.58f);
        barrierMat.color = c;
        if (barrierMat.HasProperty("_EmissionColor")) barrierMat.SetColor("_EmissionColor", c * 1.5f);
    }

    private void OnGUI()
    {
        EnsureGuiStyles();
        float scale = Mathf.Clamp(Screen.width / 1440f, 0.78f, 1.18f);
        Matrix4x4 old = GUI.matrix;
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
        float panelWidth = 335f;
        GUILayout.BeginArea(new Rect(22, 18, panelWidth, Screen.height / scale - 36));
        GUILayout.BeginVertical(panelStyle);
        uiScroll = GUILayout.BeginScrollView(uiScroll, false, true);
        GUILayout.Label("RADIATION LAB", titleStyle);
        GUILayout.Label("ИНТЕРАКТИВНЫЙ ФИЗИЧЕСКИЙ СИМУЛЯТОР", mutedStyle);
        GUILayout.Space(12);
        GUILayout.Label("СЦЕНАРИИ ЭКСПЕРИМЕНТА", headingStyle);
        GUILayout.BeginHorizontal();
        ScenarioButton("Свободный пробег", Scenario.FreePath);
        ScenarioButton("Поглощение", Scenario.Attenuation);
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        ScenarioButton("Магнитное поле", Scenario.MagneticField);
        GUILayout.EndHorizontal();
        GUILayout.Space(8);
        GUILayout.Label("ИСТОЧНИК ИЗЛУЧЕНИЯ", headingStyle);
        GUILayout.BeginHorizontal();
        ModeButton("Пучок", BeamMode.Directed);
        ModeButton("Конус", BeamMode.Cone);
        ModeButton("Луч", BeamMode.SingleRay);
        GUILayout.EndHorizontal();
        SliderRow("Интенсивность", emissionRate.ToString() + " част/с", emissionRate, 2, 100, v => emissionRate = Mathf.RoundToInt(v));
        SliderRow("Скорость", particleSpeed.ToString("0.0") + " м/с*", particleSpeed, 2, 18, v => particleSpeed = v);
        SliderRow("Энергия", particleEnergy.ToString("0.00") + " усл.", particleEnergy, 0.1f, 2f, v => particleEnergy = v);
        GUILayout.Space(7);
        GUILayout.Label("ВЗАИМОДЕЙСТВИЕ С ПРЕГРАДОЙ", headingStyle);
        GUILayout.BeginHorizontal();
        BarrierButton("Нет", BarrierMode.None);
        BarrierButton("Поглотитель", BarrierMode.Absorber);
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        BarrierButton("Отражатель", BarrierMode.Reflector);
        BarrierButton("Замедлитель", BarrierMode.Moderator);
        GUILayout.EndHorizontal();
        GUILayout.Space(8);
        GUILayout.Label("УПРАВЛЕНИЕ", headingStyle);
        GUILayout.BeginHorizontal();
        if (GUILayout.Button(simulationRunning ? "ПАУЗА" : "ПРОДОЛЖИТЬ", buttonStyle, GUILayout.Height(34))) simulationRunning = !simulationRunning;
        if (GUILayout.Button("СБРОС", buttonStyle, GUILayout.Height(34))) ResetCountersAndParticles();
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        bool trails = GUILayout.Toggle(showTrails, "Траектории", GUI.skin.toggle);
        bool field = GUILayout.Toggle(showField, "Поле", GUI.skin.toggle);
        if (trails != showTrails) showTrails = trails;
        if (field != showField)
        {
            showField = field;
            if (fieldObject != null) fieldObject.SetActive(showField && scenario == Scenario.MagneticField);
        }
        GUILayout.EndHorizontal();
        GUILayout.Space(10);
        GUILayout.Label("ПОКАЗАТЕЛИ ЭКСПЕРИМЕНТА", headingStyle);
        GUILayout.BeginHorizontal(); StatCell("АКТИВНЫЕ", ActiveParticles.ToString()); StatCell("ВЫПУЩЕНО", emitted.ToString()); GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal(); StatCell("ДЕТЕКТОР", detected.ToString()); StatCell("ПОГЛОЩЕНО", absorbed.ToString()); GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal(); StatCell("ОТРАЖЕНО", reflected.ToString()); StatCell("ДОЗА, УСЛ.", measuredDose.ToString("0.00")); GUILayout.EndHorizontal();
        GUILayout.Space(8);
        GUILayout.Label("СИСТЕМА", headingStyle);
        GUILayout.Label("FPS: " + fps.ToString("0") + "    Кадр: " + (1000f / Mathf.Max(1f, fps)).ToString("0.0") + " мс", labelStyle);
        GUILayout.Label("Память Unity: " + (Profiler.GetTotalAllocatedMemoryLong() / 1048576f).ToString("0") + " МБ", mutedStyle);
        GUILayout.Label("GPU: " + SystemInfo.graphicsDeviceName, mutedStyle);
        GUILayout.Space(6);
        GUILayout.Label("* Условные единицы учебной модели. Не использовать для оценки реальной дозы радиации.", mutedStyle);
        GUILayout.EndScrollView();
        GUILayout.EndVertical();
        GUILayout.EndArea();
        GUI.matrix = old;
    }

    private void EnsureGuiStyles()
    {
        if (guiReady) return;
        panelStyle = new GUIStyle(GUI.skin.box) { padding = new RectOffset(16, 16, 14, 14), alignment = TextAnchor.UpperLeft };
        panelStyle.normal.background = MakeTexture(new Color(0.025f, 0.055f, 0.085f, 0.94f));
        titleStyle = new GUIStyle(GUI.skin.label) { fontSize = 23, fontStyle = FontStyle.Bold, normal = { textColor = new Color(0.36f, 0.88f, 1f) } };
        headingStyle = new GUIStyle(GUI.skin.label) { fontSize = 12, fontStyle = FontStyle.Bold, margin = new RectOffset(0, 0, 8, 4), normal = { textColor = new Color(0.42f, 0.82f, 0.96f) } };
        labelStyle = new GUIStyle(GUI.skin.label) { fontSize = 12, normal = { textColor = Color.white } };
        mutedStyle = new GUIStyle(GUI.skin.label) { fontSize = 10, wordWrap = true, normal = { textColor = new Color(0.58f, 0.69f, 0.77f) } };
        buttonStyle = new GUIStyle(GUI.skin.button) { fontSize = 11, fontStyle = FontStyle.Bold, fixedHeight = 28 };
        activeButtonStyle = new GUIStyle(buttonStyle);
        activeButtonStyle.normal.background = MakeTexture(new Color(0.05f, 0.42f, 0.56f));
        activeButtonStyle.normal.textColor = Color.white;
        guiReady = true;
    }

    private Texture2D MakeTexture(Color color)
    {
        Texture2D texture = new Texture2D(1, 1);
        texture.SetPixel(0, 0, color);
        texture.Apply();
        return texture;
    }

    private void ScenarioButton(string text, Scenario value)
    {
        if (GUILayout.Button(text, scenario == value ? activeButtonStyle : buttonStyle, GUILayout.Height(30))) ApplyScenario(value);
    }
    private void ModeButton(string text, BeamMode value)
    {
        if (GUILayout.Button(text, beamMode == value ? activeButtonStyle : buttonStyle)) beamMode = value;
    }
    private void BarrierButton(string text, BarrierMode value)
    {
        if (GUILayout.Button(text, barrierMode == value ? activeButtonStyle : buttonStyle))
        {
            barrierMode = value;
            UpdateBarrierVisual();
        }
    }
    private void SliderRow(string title, string valueText, float value, float min, float max, System.Action<float> setter)
    {
        GUILayout.BeginHorizontal();
        GUILayout.Label(title, labelStyle, GUILayout.Width(110));
        float next = GUILayout.HorizontalSlider(value, min, max);
        GUILayout.Label(valueText, mutedStyle, GUILayout.Width(72));
        GUILayout.EndHorizontal();
        if (!Mathf.Approximately(value, next)) setter(next);
    }
    private void StatCell(string title, string value)
    {
        GUILayout.BeginVertical(GUI.skin.box, GUILayout.Width(140));
        GUILayout.Label(title, mutedStyle);
        GUILayout.Label(value, titleStyle);
        GUILayout.EndVertical();
    }

    private void OnDestroy()
    {
        if (particleMat != null) Destroy(particleMat);
        if (sourceMat != null) Destroy(sourceMat);
        if (detectorMat != null) Destroy(detectorMat);
        if (barrierMat != null) Destroy(barrierMat);
        if (floorMat != null) Destroy(floorMat);
        if (fieldMat != null) Destroy(fieldMat);
        if (accentMat != null) Destroy(accentMat);
    }
}
