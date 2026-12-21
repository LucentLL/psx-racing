// CITYSIM: the small stand-in for the parts of UnityEngine that live in Unity's native code (objects, scene graph).
// Unity's own managed value types (Vector3, Mathf, Color, Bounds ...) are used as they are, from the installed editor's
// UnityEngine.CoreModule.dll: the same IL on the same Mono JIT is what makes the numbers the editor's, to the bit.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;

namespace UnityEngine
{
    public struct EntityId : IEquatable<EntityId>
    {
        internal int v; public static EntityId None => default;
        public bool Equals(EntityId o) => v == o.v; public override bool Equals(object o) => o is EntityId e && e.v == v; public override int GetHashCode() => v;
        public static bool operator ==(EntityId a, EntityId b) => a.v == b.v; public static bool operator !=(EntityId a, EntityId b) => a.v != b.v;
        public static implicit operator int(EntityId e) => e.v; public static implicit operator EntityId(int i) => new EntityId { v = i };
        public override string ToString() => v.ToString(); public bool IsValid() => v != 0;
    }

    public class Object
    {
        static int nextId = 1000;
        internal bool simDead; internal string simName = ""; internal readonly int simId = Interlocked.Increment(ref nextId);
        internal bool simPersistent;
        public HideFlags hideFlags { get; set; }
        internal virtual string SimName { get => simName; set => simName = value ?? ""; }
        public string name { get => SimName; set => SimName = value; }
        public int GetInstanceID() => simId;
        public EntityId GetEntityId() => simId;
        public override int GetHashCode() => simId;
        public override bool Equals(object other) => other is Object o ? Same(this, o) : other == null && simDead;
        static bool Same(Object a, Object b) { bool na = a is null || a.simDead, nb = b is null || b.simDead; return na || nb ? na && nb : ReferenceEquals(a, b); }
        public static bool operator ==(Object x, Object y) => Same(x, y);
        public static bool operator !=(Object x, Object y) => !Same(x, y);
        public static implicit operator bool(Object o) => !(o is null) && !o.simDead;
        public override string ToString() => name + " (" + GetType().FullName + ")";

        internal virtual void SimDestroy() { simDead = true; }
        public static void Destroy(Object o) { DestroyImmediate(o); }
        public static void Destroy(Object o, float t) { }
        public static void DestroyImmediate(Object o) { if (o is null || o.simDead) return; o.SimDestroy(); }
        public static void DestroyImmediate(Object o, bool allowDestroyingAssets) => DestroyImmediate(o);
        public static void DontDestroyOnLoad(Object o) { }
        public static T Instantiate<T>(T original) where T : Object => (T)SimClone.Clone(original, null);
        public static T Instantiate<T>(T original, Transform parent) where T : Object => (T)SimClone.Clone(original, parent);
        public static T Instantiate<T>(T original, Transform parent, bool worldPositionStays) where T : Object => (T)SimClone.Clone(original, parent);
        public static T Instantiate<T>(T original, Vector3 position, Quaternion rotation) where T : Object { var c = (T)SimClone.Clone(original, null); Place(c, position, rotation); return c; }
        public static T Instantiate<T>(T original, Vector3 position, Quaternion rotation, Transform parent) where T : Object { var c = (T)SimClone.Clone(original, parent); Place(c, position, rotation); return c; }
        public static Object Instantiate(Object original) => SimClone.Clone(original, null);
        public static Object Instantiate(Object original, Transform parent) => SimClone.Clone(original, parent);
        static void Place(Object c, Vector3 p, Quaternion r) { var t = c is GameObject g ? g.transform : (c as Component)?.transform; if (t != null) t.SetPositionAndRotation(p, r); }

        public static T FindAnyObjectByType<T>() where T : Object { foreach (var o in SimScene.All<T>(false)) return o; return null; }
        public static T FindAnyObjectByType<T>(FindObjectsInactive i) where T : Object { foreach (var o in SimScene.All<T>(i == FindObjectsInactive.Include)) return o; return null; }
        public static T FindFirstObjectByType<T>() where T : Object => FindAnyObjectByType<T>();
        public static T FindFirstObjectByType<T>(FindObjectsInactive i) where T : Object => FindAnyObjectByType<T>(i);
        public static T FindObjectOfType<T>() where T : Object => FindAnyObjectByType<T>();
        public static T[] FindObjectsByType<T>() where T : Object => new List<T>(SimScene.All<T>(false)).ToArray();
        public static T[] FindObjectsByType<T>(FindObjectsInactive i) where T : Object => new List<T>(SimScene.All<T>(i == FindObjectsInactive.Include)).ToArray();
        public static T[] FindObjectsByType<T>(FindObjectsSortMode s) where T : Object => FindObjectsByType<T>();
        public static T[] FindObjectsByType<T>(FindObjectsInactive i, FindObjectsSortMode s) where T : Object => FindObjectsByType<T>(i);
        public static T[] FindObjectsOfType<T>() where T : Object => FindObjectsByType<T>();
    }

    /// <summary>Every root of the one scene there is.</summary>
    static class SimScene
    {
        internal static readonly List<GameObject> roots = new List<GameObject>();
        internal static IEnumerable<T> All<T>(bool inactive) where T : Object
        {
            foreach (var r in roots.ToArray())
            {
                if (r.simDead) continue;
                foreach (var t in r.transform.Walk())
                {
                    if (!inactive && !t.gameObject.activeInHierarchy) continue;
                    if (t.gameObject is T g) yield return g;
                    foreach (var c in t.gameObject.simComps) if (c is T x) yield return x;
                }
            }
        }
    }

    static class SimClone
    {
        internal static Object Clone(Object o, Transform parent)
        {
            if (o is null || o.simDead) throw new ArgumentException("The Object you want to instantiate is null.");
            if (o is Material m) { var mm = new Material(m); mm.name = m.name + " (Instance)"; return mm; }
            if (o is Mesh ms) { var c = ms.SimCopy(); c.name = ms.name + "(Clone)"; return c; }
            if (o is GameObject g) { var c = Go(g, parent); c.name = g.name + "(Clone)"; return c; }
            if (o is Component k) { var c = Go(k.gameObject, parent); c.name = k.gameObject.name + "(Clone)"; return c.GetComponent(k.GetType()); }
            if (o is ScriptableObject s) { var c = (ScriptableObject)Shallow(s); c.name = s.name + "(Clone)"; return c; }
            throw new NotSupportedException("citysim: Instantiate of " + o.GetType());
        }
        static object Shallow(Object s)
        {
            var c = (Object)Activator.CreateInstance(s.GetType(), true);
            for (var t = s.GetType(); t != null && t != typeof(Object); t = t.BaseType)
                foreach (var f in t.GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly))
                    if (!f.IsInitOnly && f.Name != "simGo") f.SetValue(c, f.GetValue(s));
            return c;
        }
        static GameObject Go(GameObject g, Transform parent)
        {
            var n = new GameObject(g.name) { layer = g.layer, tag = g.tag }; n.simActive = g.simActive;
            if (parent != null) n.transform.SetParent(parent, false);
            n.transform.localPosition = g.transform.localPosition; n.transform.localRotation = g.transform.localRotation; n.transform.localScale = g.transform.localScale;
            foreach (var c in g.simComps) if (!(c is Transform)) { var k = (Component)Shallow(c); k.simGo = n; n.simComps.Add(k); }
            foreach (Transform ch in g.transform) { var k = Go(ch.gameObject, n.transform); k.name = ch.name; }
            return n;
        }
    }

    public sealed class GameObject : Object
    {
        internal readonly List<Component> simComps = new List<Component>(4); internal bool simActive = true; readonly Transform simT;
        public GameObject() : this("New Game Object") { }
        public GameObject(string name) { simName = name ?? ""; simT = new Transform(); simT.simGo = this; simComps.Add(simT); SimScene.roots.Add(this); }
        public GameObject(string name, params Type[] components) : this(name) { foreach (var t in components) AddComponent(t); }
        public Transform transform => simT;
        public GameObject gameObject => this;
        public int layer { get; set; }
        public string tag { get; set; } = "Untagged";
        public bool isStatic { get; set; }
        public bool activeSelf => simActive;
        public bool activeInHierarchy { get { for (var t = simT; !(t is null); t = t.simParent) if (!t.simGo.simActive) return false; return true; } }
        public void SetActive(bool value) => simActive = value;
        public bool CompareTag(string t) => tag == t;
        public SceneManagement.Scene scene => SceneManagement.SceneManager.GetActiveScene();
        public static GameObject Find(string name) { foreach (var r in SimScene.roots) if (!r.simDead) foreach (var t in r.transform.Walk()) if (t.name == name && t.gameObject.activeInHierarchy) return t.gameObject; return null; }
        public static GameObject CreatePrimitive(PrimitiveType type) { var g = new GameObject(type.ToString()); g.AddComponent<MeshFilter>(); g.AddComponent<MeshRenderer>(); return g; }

        public T AddComponent<T>() where T : Component => (T)AddComponent(typeof(T));
        public Component AddComponent(Type t)
        {
            if (typeof(Transform).IsAssignableFrom(t)) return simT;
            var c = (Component)Activator.CreateInstance(t, true); c.simGo = this; simComps.Add(c);
            if (Attribute.IsDefined(t, typeof(ExecuteAlways), true) || Attribute.IsDefined(t, typeof(ExecuteInEditMode), true)) { c.SimSend("Awake"); if (activeInHierarchy) c.SimSend("OnEnable"); }
            return c;
        }
        public Component GetComponent(Type t) { foreach (var c in simComps) if (t.IsInstanceOfType(c) && !c.simDead) return c; return null; }
        public T GetComponent<T>() { foreach (var c in simComps) if (c is T x && !c.simDead) return x; return default; }
        public bool TryGetComponent<T>(out T component) { component = GetComponent<T>(); return component != null; }
        public T[] GetComponents<T>() { var l = new List<T>(); GetComponents(l); return l.ToArray(); }
        public void GetComponents<T>(List<T> l) { l.Clear(); foreach (var c in simComps) if (c is T x && !c.simDead) l.Add(x); }
        public T GetComponentInChildren<T>() => GetComponentInChildren<T>(false);
        public T GetComponentInChildren<T>(bool includeInactive) { foreach (var t in simT.Walk()) if (includeInactive || t.gameObject.activeInHierarchy) { var x = t.gameObject.GetComponent<T>(); if (x != null) return x; } return default; }
        public T GetComponentInParent<T>() => GetComponentInParent<T>(false);
        public T GetComponentInParent<T>(bool includeInactive) { for (var t = simT; !(t is null); t = t.simParent) { var x = t.gameObject.GetComponent<T>(); if (x != null) return x; } return default; }
        public T[] GetComponentsInChildren<T>() => GetComponentsInChildren<T>(false);
        public T[] GetComponentsInChildren<T>(bool includeInactive) { var l = new List<T>(); GetComponentsInChildren(includeInactive, l); return l.ToArray(); }
        public void GetComponentsInChildren<T>(bool includeInactive, List<T> l) { l.Clear(); foreach (var t in simT.Walk()) if (includeInactive || t.gameObject.activeInHierarchy) foreach (var c in t.gameObject.simComps) if (c is T x && !c.simDead) l.Add(x); }
        public T[] GetComponentsInParent<T>(bool includeInactive) { var l = new List<T>(); for (var t = simT; !(t is null); t = t.simParent) foreach (var c in t.gameObject.simComps) if (c is T x) l.Add(x); return l.ToArray(); }
        public void SendMessage(string m, SendMessageOptions o) { foreach (var c in simComps.ToArray()) c.SimSend(m); }
        internal override void SimDestroy()
        {
            if (simDead) return;
            if (!(simT.simParent is null)) simT.simParent.simKids.Remove(simT); else SimScene.roots.Remove(this);
            Kill();
        }
        void Kill() { foreach (var k in simT.simKids.ToArray()) k.simGo.Kill(); simT.simKids.Clear(); foreach (var c in simComps) { if (!c.simDead) c.SimGone(); c.simDead = true; } simDead = true; }
    }

    public class Component : Object
    {
        internal GameObject simGo;
        internal override string SimName { get => simGo is null ? "" : simGo.simName; set { if (!(simGo is null)) simGo.name = value; } }
        public GameObject gameObject => simGo;
        public Transform transform => simGo is null ? null : simGo.transform;
        public string tag { get => simGo.tag; set => simGo.tag = value; }
        public bool CompareTag(string t) => simGo.CompareTag(t);
        public Component GetComponent(Type t) => simGo.GetComponent(t);
        public T GetComponent<T>() => simGo.GetComponent<T>();
        public bool TryGetComponent<T>(out T component) => simGo.TryGetComponent(out component);
        public T[] GetComponents<T>() => simGo.GetComponents<T>();
        public void GetComponents<T>(List<T> l) => simGo.GetComponents(l);
        public T GetComponentInChildren<T>() => simGo.GetComponentInChildren<T>();
        public T GetComponentInChildren<T>(bool includeInactive) => simGo.GetComponentInChildren<T>(includeInactive);
        public T GetComponentInParent<T>() => simGo.GetComponentInParent<T>();
        public T GetComponentInParent<T>(bool includeInactive) => simGo.GetComponentInParent<T>(includeInactive);
        public T[] GetComponentsInChildren<T>() => simGo.GetComponentsInChildren<T>();
        public T[] GetComponentsInChildren<T>(bool includeInactive) => simGo.GetComponentsInChildren<T>(includeInactive);
        public void GetComponentsInChildren<T>(bool includeInactive, List<T> result) => simGo.GetComponentsInChildren(includeInactive, result);
        public T[] GetComponentsInParent<T>(bool includeInactive) => simGo.GetComponentsInParent<T>(includeInactive);
        public void SendMessage(string m, SendMessageOptions o) => simGo.SendMessage(m, o);
        internal void SimSend(string m) { var f = GetType().GetMethod(m, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic, null, Type.EmptyTypes, null); if (f != null) try { f.Invoke(this, null); } catch (System.Reflection.TargetInvocationException e) { Debug.LogException(e.InnerException ?? e); } }
        internal virtual void SimGone() { }
        internal override void SimDestroy() { if (simDead) return; SimGone(); simDead = true; simGo?.simComps.Remove(this); }
    }
    public class Behaviour : Component { public bool enabled { get; set; } = true; public bool isActiveAndEnabled => enabled && !(simGo is null) && simGo.activeInHierarchy; }
    public class MonoBehaviour : Behaviour
    {
        public bool useGUILayout { get; set; } public bool runInEditMode { get; set; }
        public Coroutine StartCoroutine(IEnumerator r) { return null; }
        public Coroutine StartCoroutine(string m) { return null; }
        public void StopCoroutine(Coroutine r) { } public void StopCoroutine(IEnumerator r) { } public void StopCoroutine(string r) { } public void StopAllCoroutines() { }
        public void Invoke(string m, float t) { } public void InvokeRepeating(string m, float t, float r) { } public void CancelInvoke() { } public void CancelInvoke(string m) { } public bool IsInvoking(string m) => false;
        public static void print(object o) => Debug.Log(o);
        internal override void SimGone()
        {
            if (Attribute.IsDefined(GetType(), typeof(ExecuteAlways), true) || Attribute.IsDefined(GetType(), typeof(ExecuteInEditMode), true)) { SimSend("OnDisable"); SimSend("OnDestroy"); }
        }
    }
    public class ScriptableObject : Object
    {
        public static T CreateInstance<T>() where T : ScriptableObject => (T)CreateInstance(typeof(T));
        public static ScriptableObject CreateInstance(Type t) => (ScriptableObject)Activator.CreateInstance(t, true);
    }

    public class Transform : Component, IEnumerable
    {
        internal Transform simParent; internal readonly List<Transform> simKids = new List<Transform>();
        Vector3 lp = Vector3.zero, ls = Vector3.one; Quaternion lr = Quaternion.identity;
        internal IEnumerable<Transform> Walk() { yield return this; for (int i = 0; i < simKids.Count; i++) foreach (var t in simKids[i].Walk()) yield return t; }
        bool Plain => lr.x == 0f && lr.y == 0f && lr.z == 0f && lr.w == 1f && ls.x == 1f && ls.y == 1f && ls.z == 1f;
        public Transform parent { get => simParent; set => SetParent(value, true); }
        public Transform root { get { var t = this; while (!(t.simParent is null)) t = t.simParent; return t; } }
        public int childCount => simKids.Count;
        public Transform GetChild(int i) => simKids[i];
        public int GetSiblingIndex() => simParent is null ? 0 : simParent.simKids.IndexOf(this);
        public void SetSiblingIndex(int i) { if (simParent is null) return; simParent.simKids.Remove(this); simParent.simKids.Insert(Math.Min(Math.Max(i, 0), simParent.simKids.Count), this); }
        public void SetAsFirstSibling() => SetSiblingIndex(0); public void SetAsLastSibling() => SetSiblingIndex(int.MaxValue);
        public IEnumerator GetEnumerator() => simKids.ToArray().GetEnumerator();
        public void DetachChildren() { foreach (var k in simKids.ToArray()) k.SetParent(null); }
        public bool IsChildOf(Transform p) { for (var t = this; !(t is null); t = t.simParent) if (ReferenceEquals(t, p)) return true; return false; }
        public void SetParent(Transform p) => SetParent(p, true);
        public void SetParent(Transform p, bool worldPositionStays)
        {
            if (!(p is null) && p.simDead) p = null; if (ReferenceEquals(p, simParent)) return;
            var wp = position; var wr = rotation;
            if (!(simParent is null)) simParent.simKids.Remove(this); else SimScene.roots.Remove(simGo);
            simParent = p; if (!(p is null)) p.simKids.Add(this); else SimScene.roots.Add(simGo);
            if (worldPositionStays) { position = wp; rotation = wr; }
        }
        public Transform Find(string n)
        {
            if (string.IsNullOrEmpty(n)) return null; int k = n.IndexOf('/'); string a = k < 0 ? n : n.Substring(0, k);
            foreach (var c in simKids) if (c.name == a) { if (k < 0) return c; var f = c.Find(n.Substring(k + 1)); if (f != null) return f; }
            return null;
        }
        static Vector3 Rot(Quaternion q, Vector3 v) => q * v;
        static Quaternion Inv(Quaternion q) => new Quaternion(-q.x, -q.y, -q.z, q.w);
        static Vector3 Mul(Vector3 a, Vector3 b) => new Vector3(a.x * b.x, a.y * b.y, a.z * b.z);
        static Vector3 Div(Vector3 a, Vector3 b) => new Vector3(a.x / b.x, a.y / b.y, a.z / b.z);
        public Vector3 localPosition { get => lp; set => lp = value; }
        public Quaternion localRotation { get => lr; set => lr = value; }
        public Vector3 localScale { get => ls; set => ls = value; }
        public Vector3 localEulerAngles { get => CitySim.Native.ToEuler(lr); set => lr = CitySim.Native.Euler(value.x, value.y, value.z); }
        public Vector3 eulerAngles { get => CitySim.Native.ToEuler(rotation); set => rotation = CitySim.Native.Euler(value.x, value.y, value.z); }
        public Vector3 position { get => simParent is null ? lp : simParent.TransformPoint(lp); set => lp = simParent is null ? value : simParent.InverseTransformPoint(value); }
        public Quaternion rotation { get => simParent is null ? lr : simParent.rotation * lr; set => lr = simParent is null ? value : Inv(simParent.rotation) * value; }
        public Vector3 lossyScale { get { var s = ls; for (var t = simParent; !(t is null); t = t.simParent) s = Mul(s, t.ls); return s; } }
        public void SetPositionAndRotation(Vector3 p, Quaternion r) { position = p; rotation = r; }
        public void SetLocalPositionAndRotation(Vector3 p, Quaternion r) { lp = p; lr = r; }
        public Vector3 TransformPoint(Vector3 v)
        {
            for (var t = this; !(t is null); t = t.simParent) v = t.Plain ? new Vector3(v.x + t.lp.x, v.y + t.lp.y, v.z + t.lp.z) : Rot(t.lr, Mul(t.ls, v)) + t.lp;
            return v;
        }
        public Vector3 TransformPoint(float x, float y, float z) => TransformPoint(new Vector3(x, y, z));
        public Vector3 InverseTransformPoint(Vector3 v)
        {
            if (!(simParent is null)) v = simParent.InverseTransformPoint(v);
            return Plain ? new Vector3(v.x - lp.x, v.y - lp.y, v.z - lp.z) : Div(Rot(Inv(lr), v - lp), ls);
        }
        public Vector3 TransformDirection(Vector3 v) => rotation * v;
        public Vector3 InverseTransformDirection(Vector3 v) => Inv(rotation) * v;
        public Vector3 TransformVector(Vector3 v) { for (var t = this; !(t is null); t = t.simParent) v = Rot(t.lr, Mul(t.ls, v)); return v; }
        public Vector3 InverseTransformVector(Vector3 v) { if (!(simParent is null)) v = simParent.InverseTransformVector(v); return Div(Rot(Inv(lr), v), ls); }
        public Vector3 forward { get => rotation * Vector3.forward; set => rotation = CitySim.Native.LookRotation(value, Vector3.up); }
        public Vector3 right { get => rotation * Vector3.right; set { } }
        public Vector3 up { get => rotation * Vector3.up; set { } }
        public void LookAt(Vector3 p) => rotation = CitySim.Native.LookRotation(p - position, Vector3.up);
        public void LookAt(Vector3 p, Vector3 up) => rotation = CitySim.Native.LookRotation(p - position, up);
        public void LookAt(Transform t) => LookAt(t.position);
        public void Rotate(float x, float y, float z) => lr = lr * CitySim.Native.Euler(x, y, z);
        public void Rotate(Vector3 e) => Rotate(e.x, e.y, e.z);
        public void Translate(Vector3 v) => position += rotation * v;
        public Matrix4x4 localToWorldMatrix { get { var m = CitySim.Native.TRS(lp, lr, ls); return simParent is null ? m : simParent.localToWorldMatrix * m; } }
        public Matrix4x4 worldToLocalMatrix => CitySim.Native.InverseMatrix(localToWorldMatrix);
        public bool hasChanged { get; set; }
    }
    public sealed class RectTransform : Transform { public Vector2 anchorMin { get; set; } public Vector2 anchorMax { get; set; } public Vector2 pivot { get; set; } public Vector2 sizeDelta { get; set; } public Vector2 anchoredPosition { get; set; } public Vector2 offsetMin { get; set; } public Vector2 offsetMax { get; set; } public Rect rect => new Rect(0, 0, sizeDelta.x, sizeDelta.y); }
}
