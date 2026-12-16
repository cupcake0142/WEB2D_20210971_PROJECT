using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;

public class CG2LightKeys : MonoBehaviour
{
    bool _lightsOff, _shadowsOff; // 방향성 조명 및 그림자 비활성화 토글 상태
    readonly Dictionary<Light2D, bool> _shadowWas = new(); // 그림자 끄기 전 개별 조명의 원래 그림자 설정 저장

    void Update() // L 키와 K 키 입력을 감지해 조명과 그림자 일괄 토글
    {
        var kb = Keyboard.current;
        if (kb == null) return;
        if (kb.lKey.wasPressedThisFrame)
        {
            _lightsOff = !_lightsOff;
            foreach (var l in FindObjectsByType<Light2D>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (l.lightType != Light2D.LightType.Global) l.enabled = !_lightsOff;
            Debug.Log($"[비교] L 키 — 방향 있는 조명 {(_lightsOff ? "끔 (환경광만)" : "켬")}");
        }
        if (kb.kKey.wasPressedThisFrame)
        {
            _shadowsOff = !_shadowsOff;
            foreach (var l in FindObjectsByType<Light2D>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (l.lightType == Light2D.LightType.Global) continue;
                if (_shadowsOff) { _shadowWas[l] = l.shadowsEnabled; l.shadowsEnabled = false; }
                else if (_shadowWas.TryGetValue(l, out var was)) l.shadowsEnabled = was;
            }
            Debug.Log($"[비교] K 키 — 그림자 {(_shadowsOff ? "끔" : "켬")}");
        }
    }
}