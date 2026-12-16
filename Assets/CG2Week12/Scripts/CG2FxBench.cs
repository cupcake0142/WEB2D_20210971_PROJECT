using System;
using Unity.Profiling;
using UnityEngine;

/// <summary>
/// 12주차 측정 #6 전용 — 폭발을 '게임 코드처럼' Update에서 낸다(메뉴가 잠깐 붙였다가 지운다).
///   폭발을 내는 구간은 Profiler에 'CG2 Spawn FX'로 보인다 → Window → Analysis → Profiler → CPU Usage → Hierarchy에서 직접 찾을 수 있다
/// </summary>
[AddComponentMenu("")]
public class CG2FxBench : MonoBehaviour
{
    static readonly ProfilerMarker k_Spawn = new ProfilerMarker("CG2 Spawn FX");

    public Func<Vector3, ParticleSystem> spawn;   // 어떤 코드로 낼지(Instantiate · 흔한 실수)는 메뉴가 넣는다
    public Vector3[] offsets;                      // 같은 자리 순서 — 방식마다 같은 곳에 터진다
    public int perWave = 10, waves = 15;
    public float interval = 0.3f;
    public int fired;
    public bool done;
    public int spawnFrame = -1;                    // 마지막으로 폭발을 낸 프레임
    float _t; int _idx;

    void Update()
    {
        if (done || spawn == null) return;
        _t += Time.deltaTime;
        if (fired > 0 && _t < interval) return;
        _t = 0;
        Vector3 origin = transform.position;
        using (k_Spawn.Auto())
        {
            for (int i = 0; i < perWave; i++) spawn(origin + offsets[_idx++ % offsets.Length]);
        }
        spawnFrame = Time.frameCount;
        if (++fired >= waves) done = true;
    }
}
