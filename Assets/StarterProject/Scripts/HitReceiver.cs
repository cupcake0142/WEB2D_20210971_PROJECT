using System.Collections;
using UnityEngine;

/// <summary>
/// 피격 플래시 — 10주차: Shader Graph의 _FlashAmount 값을 바꾼다.
///   스크립트는 숫자 하나만 넘기고, 색을 섞는 계산(Lerp)은 GPU가 픽셀마다 한다.
///   적마다 플래시 값이 달라야 하므로 이 렌더러만 쓰는 머티리얼 복사본을 한 번 만든다.
///   (URP 공식 문서: SRP 프로젝트에서는 MaterialPropertyBlock 대신 머티리얼을 따로 쓴다)
///   복사본은 직접 만든 것이므로 오브젝트가 사라질 때 직접 지운다.
/// </summary>
[RequireComponent(typeof(SpriteRenderer))]
public class HitReceiver : MonoBehaviour
{
    [SerializeField] float flashDuration = 0.12f;

    static readonly int AID = Shader.PropertyToID("_FlashAmount");
    SpriteRenderer _sr;
    Material _mat;
    Coroutine _co;

    void Awake()
    {
        _sr = GetComponent<SpriteRenderer>();
        _mat = _sr.material;   // .material = 이 렌더러만 쓰는 복사본을 만들어 돌려준다 (한 번만 부른다)
    }

    void OnDestroy()
    {
        if (_mat != null) Destroy(_mat);   // 복사본은 자동으로 지워지지 않는다
    }

    public void OnHit()
    {
        if (_co != null) StopCoroutine(_co);
        _co = StartCoroutine(Co());
    }

    IEnumerator Co()
    {
        // 1에서 시작해 flashDuration 동안 0으로 줄어든다. unscaledDeltaTime = 게임이 멈춰도(게임 오버 timeScale 0) 흐르는 시간
        for (float t = 0; t < flashDuration; t += Time.unscaledDeltaTime)
        {
            SetFlashAmount(1f - t / flashDuration);
            yield return null;
        }
        SetFlashAmount(0f);
    }

    public void SetFlashAmount(float v)
    {
        if (_mat != null) _mat.SetFloat(AID, Mathf.Clamp01(v));
    }

    void OnDisable() => SetFlashAmount(0f);   // 풀로 돌아간 적이 하얀 채로 다시 나오지 않게
}
