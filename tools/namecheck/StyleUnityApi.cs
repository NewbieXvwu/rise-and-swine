namespace NameCheck;

internal static class StyleUnityApi
{
	internal const string Source = """
		namespace UnityEngine
		{
			public class Object
			{
				public string name { get; set; }
				public static T FindAnyObjectByType<T>() where T : Object => default;
				public static T FindFirstObjectByType<T>() where T : Object => default;
				public static T FindObjectOfType<T>() where T : Object => default;
				public static T Instantiate<T>(T original) where T : Object => default;
			}
			public class GameObject : Object
			{
				public Transform transform { get; }
				public static GameObject Find(string name) => default;
				public static GameObject FindWithTag(string tag) => default;
				public T GetComponent<T>() => default;
				public T GetComponentInChildren<T>(bool includeInactive = false) => default;
				public T GetComponentInParent<T>(bool includeInactive = false) => default;
				public T AddComponent<T>() where T : Component => default;
			}
			public class Component : Object
			{
				public GameObject gameObject { get; }
				public Transform transform { get; }
				public T GetComponent<T>() => default;
				public T GetComponentInChildren<T>(bool includeInactive = false) => default;
				public T GetComponentInParent<T>(bool includeInactive = false) => default;
			}
			public class Behaviour : Component { }
			public class MonoBehaviour : Behaviour { }
			public class ScriptableObject : Object
			{
				public static T CreateInstance<T>() where T : ScriptableObject => default;
			}
			public class Transform : Component
			{
				public Transform parent { get; set; }
				public Vector3 position { get; set; }
				public Vector3 localPosition { get; set; }
				public Vector3 localScale { get; set; }
				public Vector3 lossyScale { get; }
				public Vector3 eulerAngles { get; set; }
				public Vector3 localEulerAngles { get; set; }
				public Vector3 up { get; set; }
				public Vector3 right { get; set; }
				public Vector3 forward { get; set; }
				public Quaternion rotation { get; set; }
				public Quaternion localRotation { get; set; }
				public Transform Find(string name) => default;
				public Transform GetChild(int index) => default;
			}
			public class RectTransform : Transform { public Rect rect { get; } public Vector2 anchoredPosition { get; set; } }
			public class Camera : Behaviour { public static Camera main { get; } public Color backgroundColor { get; set; } }
			public class Renderer : Component { public Bounds bounds { get; } public Material material { get; set; } public Material sharedMaterial { get; set; } }
			public class MeshRenderer : Renderer { }
			public class SkinnedMeshRenderer : Renderer { }
			public class SpriteRenderer : Renderer { public Sprite sprite { get; set; } public Color color { get; set; } }
			public class LineRenderer : Renderer { }
			public class ParticleSystemRenderer : Renderer { }
			public class MeshFilter : Component { public Mesh mesh { get; set; } public Mesh sharedMesh { get; set; } }
			public class Collider : Component { public Bounds bounds { get; } public Rigidbody attachedRigidbody { get; } }
			public class BoxCollider : Collider { public Vector3 center { get; set; } public Vector3 size { get; set; } }
			public class SphereCollider : Collider { public Vector3 center { get; set; } }
			public class CapsuleCollider : Collider { public Vector3 center { get; set; } }
			public class MeshCollider : Collider { public Mesh sharedMesh { get; set; } }
			public class Collider2D : Behaviour { public Bounds bounds { get; } }
			public class BoxCollider2D : Collider2D { }
			public class Rigidbody : Component { public Vector3 position { get; set; } public Vector3 linearVelocity { get; set; } public Vector3 angularVelocity { get; set; } public Quaternion rotation { get; set; } }
			public class Rigidbody2D : Component { public Vector2 position { get; set; } public Vector2 linearVelocity { get; set; } }
			public class Joint : Component { }
			public class HingeJoint : Joint { }
			public class FixedJoint : Joint { }
			public class SpringJoint : Joint { }
			public class ConfigurableJoint : Joint { }
			public class Animator : Behaviour { }
			public class Animation : Behaviour { }
			public class Motion : Object { }
			public class AnimationClip : Motion { }
			public class RuntimeAnimatorController : Object { }
			public class AudioSource : Behaviour { public AudioClip clip { get; set; } }
			public class AudioListener : Behaviour { }
			public class AudioClip : Object { }
			public class Light : Behaviour { public Color color { get; set; } }
			public class Canvas : Behaviour { }
			public class CanvasGroup : Behaviour { }
			public class ParticleSystem : Component { }
			public class TextMesh : Component { public Color color { get; set; } }
			public class Material : Object { public Texture mainTexture { get; set; } public Color color { get; set; } }
			public class Mesh : Object { public Bounds bounds { get; set; } }
			public class Sprite : Object { public Bounds bounds { get; } public Rect rect { get; } public Texture2D texture { get; } }
			public class Shader : Object { public static Shader Find(string name) => default; }
			public class Texture : Object { }
			public class Texture2D : Texture { }
			public class RenderTexture : Texture { }
			public class TextAsset : Object { }
			public class Font : Object { public string[] fontNames { get; set; } }
			public class AssetBundle : Object { public T LoadAsset<T>(string name) where T : Object => default; }
			public static class Resources { public static T Load<T>(string name) where T : Object => default; }
			public static class JsonUtility { public static T FromJson<T>(string json) => default; }
			public static class PlayerPrefs
			{
				public static void SetInt(string key, int value) { }
				public static void SetFloat(string key, float value) { }
				public static void SetString(string key, string value) { }
				public static int GetInt(string key, int defaultValue) => default;
				public static int GetInt(string key) => default;
				public static float GetFloat(string key, float defaultValue) => default;
				public static float GetFloat(string key) => default;
				public static string GetString(string key, string defaultValue) => default;
				public static string GetString(string key) => default;
				public static bool HasKey(string key) => default;
				public static void DeleteKey(string key) { }
				public static void DeleteAll() { }
				public static void Save() { }
			}
			public class SpriteMask : Renderer { }
			public class TrailRenderer : Renderer { }
			public struct Vector2 { public readonly Vector2 normalized { get; } public void Normalize() { } public void Set(float x, float y) { } }
			public struct Vector3 { public readonly Vector3 normalized { get; } public void Normalize() { } public void Set(float x, float y, float z) { } }
			public struct Vector4 { public void Normalize() { } public void Set(float x, float y, float z, float w) { } }
			public struct Quaternion { public void Normalize() { } public void Set(float x, float y, float z, float w) { } public void SetLookRotation(Vector3 forward) { } public void SetLookRotation(Vector3 forward, Vector3 upwards) { } public void SetFromToRotation(Vector3 from, Vector3 to) { } }
			public struct Bounds { public Vector3 center { get; set; } public Vector3 size { get; set; } public Vector3 extents { get; set; } public Vector3 min { get; set; } public Vector3 max { get; set; } public void Encapsulate(Vector3 point) { } public void Encapsulate(Bounds bounds) { } public void SetMinMax(Vector3 min, Vector3 max) { } public void Expand(float amount) { } public void Expand(Vector3 amount) { } }
			public struct Rect { public Vector2 position { get; set; } public Vector2 size { get; set; } public void Set(float x, float y, float width, float height) { } }
			public struct Color { }
		}
		namespace UnityEngine.Serialization
		{
			[System.AttributeUsage(System.AttributeTargets.Field, AllowMultiple = true)]
			public sealed class FormerlySerializedAsAttribute : System.Attribute
			{
				public FormerlySerializedAsAttribute(string oldName) { }
			}
		}
		namespace UnityEngine.EventSystems
		{
			public class UIBehaviour : UnityEngine.MonoBehaviour { }
			public class EventSystem : UIBehaviour { }
			public class EventTrigger : UnityEngine.MonoBehaviour { }
			public class BaseEventData { }
			public class PointerEventData : BaseEventData { }
			public interface IEventSystemHandler { }
			public interface IPointerClickHandler : IEventSystemHandler { void OnPointerClick(PointerEventData eventData); }
			public interface IPointerDownHandler : IEventSystemHandler { void OnPointerDown(PointerEventData eventData); }
			public interface IPointerUpHandler : IEventSystemHandler { void OnPointerUp(PointerEventData eventData); }
		}
		namespace UnityEngine.UI
		{
			public class Graphic : EventSystems.UIBehaviour { }
			public class MaskableGraphic : Graphic { }
			public class Image : MaskableGraphic { }
			public class RawImage : MaskableGraphic { }
			public class Text : MaskableGraphic { }
			public class Selectable : EventSystems.UIBehaviour { }
			public class Button : Selectable { }
			public class Slider : Selectable { }
			public class Toggle : Selectable { }
			public class ScrollRect : EventSystems.UIBehaviour { }
		}
		namespace TMPro
		{
			public class TMP_Text : UnityEngine.UI.MaskableGraphic { }
			public class TextMeshPro : TMP_Text { }
			public class TextMeshProUGUI : TMP_Text { }
			public class TMP_Asset : UnityEngine.ScriptableObject { }
			public class TMP_FontAsset : TMP_Asset { }
			public class TMP_SpriteAsset : TMP_Asset { }
			public class TMP_InputField : UnityEngine.UI.Selectable { }
		}
		namespace UnityEngine.Tilemaps
		{
			public class Tilemap : UnityEngine.Component { }
			public class TilemapRenderer : UnityEngine.Renderer { }
			public class TileBase : UnityEngine.ScriptableObject { }
			public class Tile : TileBase { }
		}
		namespace UnityEngine.InputSystem
		{
			public class InputControl { }
			public class InputDevice : InputControl { }
			public class Keyboard : InputDevice { public static Keyboard current { get; } }
			public class Mouse : InputDevice
			{
				public static Mouse current { get; }
				public Controls.ButtonControl leftButton { get; }
				public Controls.ButtonControl rightButton { get; }
				public Controls.Vector2Control position { get; }
				public Controls.Vector2Control scroll { get; }
			}
		}
		namespace UnityEngine.InputSystem.Controls
		{
			public class ButtonControl : InputControl { }
			public class Vector2Control : InputControl { public UnityEngine.Vector2 ReadValue() => default; }
		}
		namespace UnityEngine.UIElements
		{
			public class VisualElement { }
			public class TextField : VisualElement { public const string inputUssClassName = ""; }
			public static class UQueryExtensions
			{
				public static VisualElement Q(this VisualElement element, string name = null, string className = null) => default;
			}
		}
		namespace UnityEngine.LowLevel
		{
			public struct PlayerLoopSystem { public PlayerLoopSystem[] subSystemList; }
		}
		namespace UnityEngine.Rendering
		{
			public struct ShaderTagId { public ShaderTagId(string name) { } public string name { get; } }
			public abstract class RenderPipeline : System.IDisposable { public void Dispose() { } }
			public static class RenderPipelineManager { public static RenderPipeline currentPipeline { get; } }
		}
		namespace UnityEngine.Rendering.Universal
		{
			public class ScriptableRendererFeature : UnityEngine.ScriptableObject { }
			public class UniversalAdditionalCameraData : UnityEngine.MonoBehaviour { public System.Collections.Generic.List<UnityEngine.Camera> cameraStack { get; } }
			public static class CameraExtensions
			{
				public static UniversalAdditionalCameraData GetUniversalAdditionalCameraData(this UnityEngine.Camera camera) => default;
			}
		}
		namespace Newtonsoft.Json.Linq
		{
			public enum JTokenType { None, Object, Array, Constructor, Property, Comment, Integer, Float, String, Boolean, Null, Undefined, Date, Raw, Bytes, Guid, Uri, TimeSpan }
			public abstract class JToken { public virtual JToken this[object key] { get => default; set { } } public virtual JTokenType Type { get; } }
			public abstract class JContainer : JToken { }
			public class JObject : JContainer { public JToken this[string propertyName] { get => default; set { } } }
			public class JArray : JContainer { public JToken this[int index] { get => default; set { } } }
			public class JValue : JToken { }
		}
		namespace UnityEditor
		{
			public class Editor : UnityEngine.ScriptableObject { public UnityEngine.Object target { get; } }
			public class EditorWindow : UnityEngine.ScriptableObject { }
			public class SerializedObject { public SerializedProperty FindProperty(string name) => default; }
			public class SerializedProperty
			{
				public UnityEngine.Object objectReferenceValue { get; set; }
				public string stringValue { get; set; }
				public SerializedProperty FindPropertyRelative(string relativePropertyPath) => default;
			}
			public class ShaderData
			{
				public class Pass { public UnityEngine.Rendering.ShaderTagId FindTagValue(UnityEngine.Rendering.ShaderTagId tag) => default; }
			}
			public static class AssetDatabase
			{
				public static T LoadAssetAtPath<T>(string path) where T : UnityEngine.Object => default;
			}
			public class PropertyModification { public UnityEngine.Object target; public string propertyPath; }
			public static class PrefabUtility
			{
				public static PropertyModification[] GetPropertyModifications(UnityEngine.Object targetPrefab) => default;
			}
		}
		""";
}
