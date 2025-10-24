// SkyboxControllerTMP.cs

using PRT;
using UnityEngine;
using UnityEngine.UI;
using TMPro; // ★ 关键：引入 TextMeshPro 命名空间

public class SkyboxControllerTMP : MonoBehaviour
{
    public PRTEnvironmentSH[] environmentSHs;

    static readonly int _EnvSHr = Shader.PropertyToID("_EnvSHr");
    static readonly int _EnvSHg = Shader.PropertyToID("_EnvSHg");
    static readonly int _EnvSHb = Shader.PropertyToID("_EnvSHb");
    static readonly int _EnvRot = Shader.PropertyToID("_EnvRot");
    
    [Header("Skyboxes (assign in Inspector)")]
    public Material[] skyboxes;

    [Header("UI (TextMeshPro)")]
    public TMP_Dropdown skyboxDropdown;   // ★ 用 TMP_Dropdown
    public Slider rotationSlider;         // Slider 仍用 UGUI 的

    [Header("Rotation")]
    [Tooltip("Degrees per second. Slider will drive this value.")]
    public float rotationSpeed = 0f;

    private int _index = 0;
    
    private string rotationProperty = "_Rotation";

    private void Awake()
    {
        // 容错：如果 Inspector 没拖全，尝试在子节点里找（按常见命名）
        if (!skyboxDropdown)  skyboxDropdown  = GetComponentInChildren<TMP_Dropdown>(true);
        if (!rotationSlider)  rotationSlider  = GetComponentInChildren<Slider>(true);
    }

    private void Start()
    {
        // 初始化下拉列表
        if (skyboxDropdown)
        {
            skyboxDropdown.ClearOptions();
            if (skyboxes != null && skyboxes.Length > 0)
            {
                var options = new System.Collections.Generic.List<TMP_Dropdown.OptionData>();
                foreach (var mat in skyboxes)
                {
                    if (mat) options.Add(new TMP_Dropdown.OptionData(mat.name));
                }
                skyboxDropdown.AddOptions(options);
                skyboxDropdown.onValueChanged.AddListener(OnSkyboxChanged);
            }
        }

        if (rotationSlider)
            rotationSlider.onValueChanged.AddListener(OnRotationSpeedChanged);

        // 默认应用第一个 Skybox
        if (skyboxes != null && skyboxes.Length > 0 && skyboxes[0])
        {
            RenderSettings.skybox = skyboxes[0];
            TrySetRotation(RenderSettings.skybox, 0f); // 初始化 Rotation
            DynamicGI.UpdateEnvironment();
            
            Shader.SetGlobalVectorArray(_EnvSHr, environmentSHs[0].r);
            Shader.SetGlobalVectorArray(_EnvSHg, environmentSHs[0].g);
            Shader.SetGlobalVectorArray(_EnvSHb, environmentSHs[0].b);
        }
    }

    private void Update()
    {
        if (RenderSettings.skybox)
        {
            float current = 0f;
            if (RenderSettings.skybox.HasProperty(rotationProperty))
                current = RenderSettings.skybox.GetFloat(rotationProperty);

            current += rotationSpeed * Time.deltaTime; // 度/秒
            TrySetRotation(RenderSettings.skybox, current);
            
            Quaternion q = Quaternion.Euler(0f, current, 0f);
            Matrix4x4 rot = Matrix4x4.Rotate(q);

            SH.RotateSHColor(environmentSHs[_index].r,environmentSHs[_index].g,environmentSHs[_index].b, rot,
                out Vector4[] rotatedR,out Vector4[] rotatedG,out Vector4[] rotatedB);

            Shader.SetGlobalVectorArray(_EnvSHr, rotatedR);
            Shader.SetGlobalVectorArray(_EnvSHg, rotatedG);
            Shader.SetGlobalVectorArray(_EnvSHb, rotatedB);
        }
    }

    private void OnSkyboxChanged(int index)
    {
        if (skyboxes == null || index < 0 || index >= skyboxes.Length) return;
        var mat = skyboxes[index];
        if (!mat) return;
        
        _index = index;

        RenderSettings.skybox = mat;
        // 切换后保持当前旋转速度驱动的角度（不归零）
        TrySetRotation(mat, mat.HasProperty(rotationProperty) ? mat.GetFloat(rotationProperty) : 0f);
        DynamicGI.UpdateEnvironment();
        

        float angleDeg = mat.HasProperty(rotationProperty) ? mat.GetFloat(rotationProperty) : 0f;
        Quaternion q = Quaternion.Euler(0f, angleDeg, 0f);
        Matrix4x4 rot = Matrix4x4.Rotate(q);

        SH.RotateSHColor(environmentSHs[index].r,environmentSHs[index].g,environmentSHs[index].b, rot,
        out Vector4[] rotatedR,out Vector4[] rotatedG,out Vector4[] rotatedB);

        Shader.SetGlobalVectorArray(_EnvSHr, rotatedR);
        Shader.SetGlobalVectorArray(_EnvSHg, rotatedG);
        Shader.SetGlobalVectorArray(_EnvSHb, rotatedB);
    }

    private void OnRotationSpeedChanged(float value)
    {
        rotationSpeed = value;
    }

    private void TrySetRotation(Material mat, float value)
    {
        if (!mat) return;
        if (!mat.HasProperty(rotationProperty))
        {
            // 仅一次提醒，避免每帧刷log
            // 你也可以加个 bool 标志做一次性警告
            // Debug.LogWarning($"Skybox material {mat.name} has no '{rotationProperty}' property.");
            return;
        }
        mat.SetFloat(rotationProperty, value);
    }
}
