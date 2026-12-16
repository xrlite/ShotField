using System.Collections.Generic;
using ByteDance.PICO.SpatialAdapter;
using UnityEngine;
using UnityEngine.InputSystem.EnhancedTouch;
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;

/// <summary>
/// SP01 空间层「脚本是否真的在跑 + 空间输入是否可达」探针。
/// 只做观测与日志，不改场景内容。用于决定旧工作台交互能否迁移到 Spatial 路线。
/// </summary>
public class SpatialFlowProbe : MonoBehaviour
{
    [SerializeField] float m_HeartbeatSeconds = 2f;

    float m_Timer;
    int m_TapCount;
    readonly HashSet<int> m_LiveInteractions = new HashSet<int>();

    void OnEnable()
    {
        EnhancedTouchSupport.Enable();
        Debug.Log("[PROBE] OnEnable : enhanced touch ready");
    }

    void OnDisable()
    {
        EnhancedTouchSupport.Disable();
        m_LiveInteractions.Clear();
    }

    void Start()
    {
        var cam = Camera.main;
        Debug.Log($"[PROBE] Start : scene={(gameObject.scene.IsValid() ? gameObject.scene.name : "none")}" +
                  $" cameras={Camera.allCamerasCount} main={(cam != null ? cam.name : "null")}" +
                  $" renderers={FindObjectsByType<Renderer>(FindObjectsInactive.Exclude).Length}");
    }

    void Update()
    {
        int activeTouches = EnhancedTouchSupport.enabled ? Touch.activeTouches.Count : 0;
        m_Timer += Time.deltaTime;
        if (m_Timer >= m_HeartbeatSeconds)
        {
            m_Timer = 0f;
            float fps = Time.smoothDeltaTime > 0.00001f ? 1f / Time.smoothDeltaTime : 0f;
            Debug.Log($"[PROBE] alive : frames={Time.frameCount} fps={fps:F1} taps={m_TapCount} touches={activeTouches}");
        }

        if (!EnhancedTouchSupport.enabled) return;
        foreach (var touch in Touch.activeTouches)
        {
            SpatialInputState state = SpatialInputSupport.GetInputState(touch);
            int id = state.interactionId;

            switch (state.phase)
            {
                case TouchPhase.Began:
                    m_LiveInteractions.Add(id);
                    Debug.Log($"[PROBE] began : id={id} type={state.type} target={(state.targetObject != null ? state.targetObject.name : "null")}");
                    break;

                case TouchPhase.Ended:
                case TouchPhase.Canceled:
                case TouchPhase.None:
                    if (m_LiveInteractions.Remove(id) && state.phase == TouchPhase.Ended)
                    {
                        m_TapCount++;
                        Debug.Log($"[PROBE] tap#{m_TapCount} : id={id} target={(state.targetObject != null ? state.targetObject.name : "null")}");
                    }
                    break;
            }
        }
    }
}
