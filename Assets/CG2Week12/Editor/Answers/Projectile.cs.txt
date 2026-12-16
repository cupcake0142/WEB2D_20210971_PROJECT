using System.Collections;
using UnityEngine;

/// <summary>
/// 발사체 — 12주차: Trail Renderer 꼬리
///   ① 풀에서 다시 나오면 꼬리를 지운다(Clear) — 안 지우면 지난번 사라진 자리에서 새 자리까지 긴 선이 그어진다
///   ② 사라질 때 꼬리가 자연스럽게 줄어든다 — 몸만 숨기고, 꼬리 길이(time)만큼 기다린 뒤 풀에 돌려준다
/// </summary>
[RequireComponent(typeof(Rigidbody2D))]
public class Projectile : MonoBehaviour
{
    Rigidbody2D _rb; ObjectPool _pool; Vector2 _start; float _dmg, _range;
    TrailRenderer _trail; SpriteRenderer _sr; Collider2D _col; bool _retiring;   // 12주차

    void Awake()
    {
        _rb = GetComponent<Rigidbody2D>();
        _rb.gravityScale = 0f;
        _trail = GetComponent<TrailRenderer>();
        _sr = GetComponent<SpriteRenderer>();
        _col = GetComponent<Collider2D>();
    }

    public void Init(Vector2 dir, float spd, float dmg, float rng, ObjectPool pool = null)
    {
        _dmg = dmg; _range = rng; _pool = pool; _start = transform.position;
        // Unity 6000.5 대응: linearVelocity 유지
        _rb.linearVelocity = dir * spd;
        transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg);
        // 12주차: 새 발사체처럼 — 몸 · 충돌 · 빛을 켜고, 꼬리는 지금 자리에서 다시 시작
        _retiring = false;
        if (_sr) _sr.enabled = true;
        if (_col) _col.enabled = true;
        foreach (Transform c in transform) c.gameObject.SetActive(true);
        if (_trail) { _trail.Clear(); _trail.emitting = true; }
    }

    void Update()
    {
        if (!_retiring && Vector2.Distance(_start, transform.position) >= _range) Retire();
    }

    void OnTriggerEnter2D(Collider2D c)
    {
        if (_retiring || !c.CompareTag("Enemy")) return;
        c.GetComponent<Health>()?.TakeDamage(_dmg);
        Retire();
    }

    void Retire()
    {
        _rb.linearVelocity = Vector2.zero;
        if (_trail == null) { Return(); return; }
        // 몸은 바로 숨기고 꼬리는 남긴다 — 꼬리는 time초 동안 스스로 줄어든다
        _retiring = true;
        if (_sr) _sr.enabled = false;
        if (_col) _col.enabled = false;
        foreach (Transform c in transform) c.gameObject.SetActive(false);
        _trail.emitting = false;
        StartCoroutine(ReturnLater(_trail.time));
    }

    IEnumerator ReturnLater(float t)
    {
        yield return new WaitForSeconds(t);
        Return();
    }

    void Return()
    {
        if (_pool != null) _pool.Return(gameObject);
        else gameObject.SetActive(false);
    }
}
