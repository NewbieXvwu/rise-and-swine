#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

// Test-only driver for the real MainMenu wheel path. It opens the real
// LootWheelPopup, starts a fixed-seed spin, and records every FixedUpdate plus
// every GuiManager raycast in a bit-exact text trace. The test assembly calls
// it through reflection because it cannot reference Assembly-CSharp.
public static class WheelTraceTestSupport
{
	private const string ProgressKey = "56SA%FG42Dv5#4aG67f2";

	private static Runner s_runner;
	private static bool s_previousMute;
	private static string s_previousProfile;
	private static bool s_previousSkipLogin;
	private static float s_previousCaptureDeltaTime;

	public static bool Finished { get; private set; }

	public static string Failure { get; private set; }

	public static string TracePath { get; private set; }

	public static void Begin(string profileDirectory, string tracePath, int seed)
	{
		Finished = false;
		Failure = null;
		TracePath = Path.GetFullPath(tracePath);
		Directory.CreateDirectory(Path.GetDirectoryName(TracePath));
		s_previousMute = EditorUtility.audioMasterMute;
		EditorUtility.audioMasterMute = true;
		s_previousSkipLogin = HatchManager.SkipOnlineLoginForTests;
		HatchManager.SkipOnlineLoginForTests = true;
		s_previousCaptureDeltaTime = Time.captureDeltaTime;
		Time.captureDeltaTime = 1f / 60f;
		s_previousProfile = WPFPrefs.TestProfilePath;
		WPFPrefs.TestProfilePath = Path.GetFullPath(profileDirectory);
		UnityEngine.Random.InitState(seed);
		if (s_runner != null)
		{
			UnityEngine.Object.Destroy(s_runner.gameObject);
		}
		var host = new GameObject("Wheel trace");
		UnityEngine.Object.DontDestroyOnLoad(host);
		s_runner = host.AddComponent<Runner>();
		s_runner.Seed = seed;
	}

	public static void End()
	{
		GuiManager.RaycastTraced = null;
		if (s_runner != null)
		{
			UnityEngine.Object.Destroy(s_runner.gameObject);
			s_runner = null;
		}
		WPFPrefs.TestProfilePath = s_previousProfile;
		HatchManager.SkipOnlineLoginForTests = s_previousSkipLogin;
		Time.captureDeltaTime = s_previousCaptureDeltaTime;
		EditorUtility.audioMasterMute = s_previousMute;
	}

	private sealed class Runner : MonoBehaviour
	{
		public int Seed;
		private Recorder m_recorder;

		private void Start()
		{
			StartCoroutine(Run(this));
		}

		private static IEnumerator Drive(Runner runner)
		{
			SceneManager.LoadScene("SplashScreen", LoadSceneMode.Single);
			yield return WaitFor(
				() => SceneManager.GetActiveScene().name == "MainMenu" && UnityEngine.Object.FindAnyObjectByType<MainMenu>() != null,
				"the main menu", 60f);

			LootWheelPopup popup = UnityEngine.Object.FindAnyObjectByType<LootWheelPopup>(FindObjectsInactive.Include);
			Require(popup != null, "MainMenu has no LootWheelPopup.");
			LootWheel wheel = popup.GetComponentInChildren<LootWheel>(true);
			Require(wheel != null, "LootWheelPopup has no LootWheel.");
			GameObject root = wheel.transform.root.gameObject;
			Require(root.name == "LootWheel", "The wheel's scene root is not named LootWheel.");

			runner.m_recorder = runner.gameObject.AddComponent<Recorder>();
			runner.m_recorder.Begin(root, popup, wheel, runner.Seed);
			runner.m_recorder.Mark("open");
			popup.Open();
			yield return WaitFor(() => wheel.Initialized, "the wheel to initialize", 20f);
			yield return new WaitForSeconds(0.6f);
			runner.m_recorder.Mark("settled");
			UnityEngine.Random.InitState(runner.Seed);
			runner.m_recorder.Mark("spin");
			wheel.Spin();
			// The spin coroutine waits on fixed updates; give it enough real
			// frames to finish and then sample the settled wheel.
			yield return WaitFor(() => !runner.m_recorder.IsSpinning, "the wheel spin to finish", 30f);
			for (int i = 0; i < 10; i++)
			{
				yield return new WaitForFixedUpdate();
			}
			runner.m_recorder.Mark("done");
			runner.m_recorder.Finish();
		}

		private static IEnumerator Run(Runner runner)
		{
			var stack = new Stack<IEnumerator>();
			stack.Push(Drive(runner));
			while (stack.Count > 0)
			{
				object current;
				try
				{
					if (!stack.Peek().MoveNext())
					{
						stack.Pop();
						continue;
					}
					current = stack.Peek().Current;
				}
				catch (Exception exception)
				{
					Failure = exception is TimeoutException
						? exception.Message
						: exception.GetType().Name + ": " + exception.Message + "\n" + exception.StackTrace;
					Finished = true;
					yield break;
				}
				if (current is IEnumerator nested)
				{
					stack.Push(nested);
					continue;
				}
				yield return current;
			}
			Finished = true;
		}
	}

	private sealed class Recorder : MonoBehaviour
	{
		private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
		private GameObject m_root;
		private LootWheel m_wheel;
		private Rigidbody m_body;
		private object m_spinner;
		private PropertyInfo m_spinning;
		private Transform m_rootBone;
		private Transform m_shakeBone;
		private Collider[] m_colliders;
		private readonly StringBuilder m_text = new StringBuilder();
		private readonly List<string> m_rayLines = new List<string>();
		private int m_seed;
		private int m_fixedIndex;

		public bool IsSpinning
		{
			get
			{
				return m_spinner != null && m_spinning != null && (bool)m_spinning.GetValue(m_spinner);
			}
		}

		public void Begin(GameObject root, LootWheelPopup popup, LootWheel wheel, int seed)
		{
			m_root = root;
			m_wheel = wheel;
			m_seed = seed;
			m_body = (Rigidbody)typeof(LootWheel).GetField("wheelRigidbody", PrivateInstance).GetValue(wheel);
			m_spinner = typeof(LootWheel).GetField("spinner", PrivateInstance).GetValue(wheel);
			m_spinning = m_spinner.GetType().GetProperty("IsSpinning");
			m_rootBone = root.transform.Find("SkeletonUtility-Root/root");
			m_shakeBone = root.transform.Find("SkeletonUtility-Root/root/BN_Shake");
			m_colliders = root.GetComponentsInChildren<Collider>(true);
			Array.Sort(m_colliders, (a, b) => Path(a.transform).CompareTo(Path(b.transform)));
			m_text.Append("# seed ").Append(seed).Append('\n');
			m_text.Append("# root ").Append(Path(root.transform)).Append('\n');
			GuiManager.RaycastTraced = OnRaycast;
		}

		public void Mark(string name)
		{
			m_text.Append("S|").Append(name).Append('|').Append(m_fixedIndex).Append('\n');
		}

		private void FixedUpdate()
		{
			if (m_root == null)
			{
				return;
			}
			m_text.Append("F|").Append(m_fixedIndex).Append('|').Append(Time.frameCount).Append('|').Append(Bits(Time.fixedTime)).Append('|');
			AppendTransform(m_root.transform);
			m_text.Append('|');
			AppendTransform(m_rootBone);
			m_text.Append('|');
			AppendTransform(m_shakeBone);
			m_text.Append('|');
			AppendTransform(m_body != null ? m_body.transform : null);
			m_text.Append('|');
			AppendRigidbody();
			m_text.Append('\n');
			for (int i = 0; i < m_colliders.Length; i++)
			{
				Collider collider = m_colliders[i];
				if (collider == null)
				{
					continue;
				}
				m_text.Append("C|").Append(m_fixedIndex).Append('|').Append(Path(collider.transform)).Append('|');
				AppendTransform(collider.transform);
				m_text.Append('|').Append(Bits(collider.bounds.center)).Append('|').Append(Bits(collider.bounds.extents)).Append('|').Append(collider.enabled ? '1' : '0').Append('\n');
			}
			for (int i = 0; i < m_rayLines.Count; i++)
			{
				m_text.Append(m_rayLines[i]).Append('\n');
			}
			m_rayLines.Clear();
			m_fixedIndex++;
		}

		private void OnRaycast(Ray ray, bool hit, RaycastHit result)
		{
			if (m_root == null)
			{
				return;
			}
			string colliderPath = hit && result.collider != null ? Path(result.collider.transform) : string.Empty;
			m_rayLines.Add("R|" + m_fixedIndex + "|" + Time.frameCount + "|" + Bits(Time.fixedTime) + "|" + Bits(ray.origin) + "|" + Bits(ray.direction) + "|" + (hit ? '1' : '0') + "|" + Bits(result.point) + "|" + Bits(result.normal) + "|" + colliderPath);
		}

		public void Finish()
		{
			GuiManager.RaycastTraced = null;
			File.WriteAllText(WheelTraceTestSupport.TracePath, m_text.ToString());
		}

		private void AppendRigidbody()
		{
			if (m_body == null)
			{
				m_text.Append("none");
				return;
			}
			m_text.Append(Bits(m_body.position)).Append('|').Append(Bits(m_body.rotation)).Append('|').Append(Bits(m_body.linearVelocity)).Append('|').Append(Bits(m_body.angularVelocity)).Append('|').Append(m_body.isKinematic ? '1' : '0');
		}

		private void AppendTransform(Transform transform)
		{
			if (transform == null)
			{
				m_text.Append("none");
				return;
			}
			m_text.Append(Bits(transform.localPosition)).Append('|').Append(Bits(transform.localRotation)).Append('|').Append(Bits(transform.localScale));
		}

		private static string Path(Transform transform)
		{
			string path = transform.name;
			for (Transform parent = transform.parent; parent != null; parent = parent.parent)
			{
				path = parent.name + "/" + path;
			}
			return path;
		}

		private static string Bits(float value)
		{
			return BitConverter.SingleToInt32Bits(value).ToString("X8");
		}

		private static string Bits(Vector3 value)
		{
			return Bits(value.x) + Bits(value.y) + Bits(value.z);
		}

		private static string Bits(Quaternion value)
		{
			return Bits(value.x) + Bits(value.y) + Bits(value.z) + Bits(value.w);
		}
	}

	private static IEnumerator WaitFor(Func<bool> condition, string description, float timeout)
	{
		float deadline = Time.realtimeSinceStartup + timeout;
		while (!condition())
		{
			if (Time.realtimeSinceStartup > deadline)
			{
				throw new TimeoutException("Timed out waiting for " + description + ".");
			}
			yield return null;
		}
	}

	private static void Require(bool condition, string message)
	{
		if (!condition) throw new InvalidOperationException(message);
	}
}
#endif
