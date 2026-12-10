#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using RiseAndSwine.Core;
using RiseAndSwine.Menus;
using RiseAndSwine.Online;
using RiseAndSwine.Parts;
using RiseAndSwine.Rewards;
using RiseAndSwine.Saves;
using RiseAndSwine.Store;
using RiseAndSwine.Ui;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RiseAndSwine.TestSupport
{
	/// <summary>Drives and traces the main menu's loot wheel for the wheel trace tests.</summary>
	// Test-only driver for the real MainMenu wheel path. It opens the real
	// LootWheelPopup, starts a fixed-seed spin, and records every FixedUpdate plus
	// every GuiManager raycast in a bit-exact text trace. The test assembly calls
	// it through reflection because it cannot reference Assembly-CSharp.
	public static class WheelTraceTestSupport
	{
		private const string ProgressKey = "56SA%FG42Dv5#4aG67f2";

		// Real-time limits for the waits below: generous, because they only bound a hung test.
		private const float InitTimeoutSeconds = 20f;
		private const float LongTimeoutSeconds = 30f;
		// Frames the popup gets to lay out before the Spin button is looked up.
		private const int LayoutFrames = 3;
		// Physics steps the payout gets to settle before the trace ends.
		private const int SettleSteps = 10;

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			s_runner = null;
			s_active = false;
			s_previousMute = false;
			s_previousProfile = null;
			s_previousSkipLogin = false;
			s_previousCaptureDeltaTime = 0f;
			s_previousTimeScale = 0f;
			s_previousCaptureFramerate = 0;
			Finished = false;
			Failure = null;
			TracePath = null;
			GrantedReward = null;
		}

		private static Runner s_runner;
		private static bool s_active;
		private static bool s_previousMute;
		private static string s_previousProfile;
		private static bool s_previousSkipLogin;
		private static float s_previousCaptureDeltaTime;
		private static float s_previousTimeScale;
		private static int s_previousCaptureFramerate;

		public static bool Finished { get; private set; }

		public static string Failure { get; private set; }

		public static string TracePath { get; private set; }

		public static string GrantedReward { get; private set; }

		public static bool PopupReady => s_runner != null && s_runner.Popup != null && s_runner.Popup.IsOpen &&
			s_runner.Popup.GetComponentInChildren<LootWheel>(true).Initialized;

		public static string BeforeInventory => s_runner != null ? s_runner.BeforeInventory : null;

		public static string AfterInventory => s_runner != null ? s_runner.AfterInventory : null;

		// End restores everything Begin changed, also when Begin throws half way
		// or closing the popup throws; the tests call it from their finally and
		// their tear-down, so it runs once. A test left on the trace's profile
		// would make every later test read and save it.
		public static void Begin(string profileDirectory, string tracePath, int seed)
		{
			End();
			Finished = false;
			Failure = null;
			TracePath = Path.GetFullPath(tracePath);
			GrantedReward = null;
			s_active = true;
			try
			{
				s_previousMute = EditorUtility.audioMasterMute;
				s_previousSkipLogin = HatchManager.SkipOnlineLoginForTests;
				s_previousCaptureDeltaTime = Time.captureDeltaTime;
				s_previousCaptureFramerate = Time.captureFramerate;
				s_previousTimeScale = Time.timeScale;
				s_previousProfile = WPFPrefs.TestProfilePath;

				Directory.CreateDirectory(Path.GetDirectoryName(TracePath));
				EditorUtility.audioMasterMute = true;
				HatchManager.SkipOnlineLoginForTests = true;
				Time.captureFramerate = 60;
				Time.timeScale = 0f;
				TestProfile.Use(profileDirectory);
				UnityEngine.Random.InitState(seed);
				var host = new GameObject("Wheel trace");
				UnityEngine.Object.DontDestroyOnLoad(host);
				s_runner = host.AddComponent<Runner>();
				s_runner.Seed = seed;
			}
			catch
			{
				End();
				throw;
			}
		}

		public static void End()
		{
			if (!s_active)
			{
				return;
			}
			s_active = false;
			try
			{
				GuiManager.RaycastTraced = null;
				if (s_runner != null)
				{
					try
					{
						s_runner.ClosePopup();
					}
					finally
					{
						UnityEngine.Object.Destroy(s_runner.gameObject);
						s_runner = null;
					}
				}
			}
			finally
			{
				WPFPrefs.TestProfilePath = s_previousProfile;
				HatchManager.SkipOnlineLoginForTests = s_previousSkipLogin;
				Time.captureDeltaTime = s_previousCaptureDeltaTime;
				Time.captureFramerate = s_previousCaptureFramerate;
				Time.timeScale = s_previousTimeScale;
				EditorUtility.audioMasterMute = s_previousMute;
			}
		}

		public static IEnumerator CloseWheelDuringTeardown()
		{
			s_runner.StopAllCoroutines();
			// DailyChallenge polls the configuration every frame until TimeManager's
			// first time check, five seconds after the session starts. A real quit runs
			// no frame after the managers are destroyed, but the test keeps playing until
			// ExitPlayMode, so let startup finish before destroying anything.
			yield return WaitFor(() => Singleton<DailyChallenge>.Instance.Initialized, "daily challenges to initialize", LongTimeoutSeconds);
			LootWheelPopup popup = s_runner.Popup;
			popup.Close();

			int closed = 0;
			void CountClose(UIEvent data)
			{
				if (data.type == UIEvent.Type.ClosedLootWheel) closed++;
			}
			EventManager.Connect<UIEvent>(CountClose);
			try
			{
				ResourceBar resourceBar = ResourceBar.Instance;
				resourceBar.ShowItem(ResourceBar.Item.Scrap, true);
				popup.Open();
				yield return WaitFor(() => PopupReady, "the reopened wheel to initialize", InitTimeoutSeconds);
				Require(!resourceBar.IsItemActive(ResourceBar.Item.Scrap), "The open wheel did not hide scrap.");

				const BindingFlags privateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
				typeof(LootWheelPopup).GetMethod("OnApplicationQuit", privateInstance).Invoke(popup, null);
				popup.Close();
				Require(closed == 0, "The wheel sent a close notification during application quit.");
				Require(!resourceBar.IsItemActive(ResourceBar.Item.Scrap), "The wheel restored scrap during application quit.");
				// Continue the fixture after simulating the quit callback.
				typeof(LootWheelPopup).GetField("m_quitting", privateInstance).SetValue(popup, false);

				popup.Open();
				yield return WaitFor(() => PopupReady, "the wheel to initialize with live listeners", InitTimeoutSeconds);
				GameObject resourceBarRoot = resourceBar.gameObject;
				UnityEngine.Object.DestroyImmediate(resourceBar);
				Require(PlayerProgressBar.Instance != null, "The progress listener did not survive removal of the ResourceBar component.");
				popup.Close();
				Require(closed == 1, "The wheel did not notify its live close listeners exactly once.");
				Require(ResourceBar.Existing == null, "A close listener recreated the resource bar during teardown.");
				UnityEngine.Object.DestroyImmediate(resourceBarRoot);

				popup.Open();
				yield return WaitFor(() => PopupReady, "the wheel to initialize before removing game configuration", InitTimeoutSeconds);
				GameConfigurationManager configuration = Singleton<GameConfigurationManager>.Instance;
				Require(configuration != null, "The wheel test started without game configuration.");
				UnityEngine.Object.DestroyImmediate(ResourceBar.Existing);
				UnityEngine.Object.DestroyImmediate(configuration);
				popup.Close();
				Require(closed == 1, "The wheel sent a close notification after game configuration was destroyed.");
				Require(ResourceBar.Existing == null, "Closing the wheel recreated the resource bar without game configuration.");
			}
			finally
			{
				EventManager.Disconnect<UIEvent>(CountClose);
			}
		}

		private sealed class Runner : MonoBehaviour
		{
			public int Seed;
			private Recorder m_recorder;

			public LootWheelPopup Popup { get; private set; }

			public string BeforeInventory => m_recorder != null ? m_recorder.BeforeInventory : null;

			public string AfterInventory => m_recorder != null ? m_recorder.AfterInventory : null;

			private Button m_pendingButton;
			private bool m_clickDone;

			public void ClosePopup()
			{
				if (Popup != null && Popup.IsOpen)
				{
					Popup.Close();
				}
			}

			private void Start()
			{
				StartCoroutine(Run(this));
			}

			private void FixedUpdate()
			{
				if (m_pendingButton != null && !m_clickDone)
				{
					UnityEngine.Random.InitState(Seed);
					m_clickDone = TryClick(m_pendingButton);
				}
			}

			private static IEnumerator Drive(Runner runner)
			{
				// The previous test may have left MainMenu loaded, and LoadScene only
				// replaces it on the next frame; wait for a new one.
				bool menuLoaded = false;
				UnityEngine.Events.UnityAction<Scene, LoadSceneMode> onLoaded = (scene, mode) => menuLoaded |= scene.name == "MainMenu";
				SceneManager.sceneLoaded += onLoaded;
				SceneManager.LoadScene("SplashScreen", LoadSceneMode.Single);
				yield return WaitFor(
					() => menuLoaded && UnityEngine.Object.FindAnyObjectByType<MainMenu>() != null,
					"the main menu", 60f);
				SceneManager.sceneLoaded -= onLoaded;

				LootWheelPopup popup = UnityEngine.Object.FindAnyObjectByType<LootWheelPopup>(FindObjectsInactive.Include);
				Require(popup != null, "MainMenu has no LootWheelPopup.");
				LootWheel wheel = popup.GetComponentInChildren<LootWheel>(true);
				Require(wheel != null, "LootWheelPopup has no LootWheel.");
				GameObject root = wheel.transform.root.gameObject;
				Require(root.name == "LootWheel", "The wheel's scene root is not named LootWheel.");

				runner.m_recorder = runner.gameObject.AddComponent<Recorder>();
				runner.m_recorder.Begin(root, popup, wheel, runner.Seed);
				runner.m_recorder.Mark("open");
				runner.Popup = popup;
				popup.Open();
				yield return WaitFor(() => wheel.Initialized, "the wheel to initialize", InitTimeoutSeconds);
				for (int i = 0; i < LayoutFrames; i++)
				{
					yield return null;
				}
				Button spinButton = FindSpinButton(root);
				Require(spinButton != null, "Could not find the popup's Spin button.");
				runner.m_recorder.Mark("ready");
				Time.timeScale = 1f;
				runner.m_recorder.Mark("spin");
				runner.m_pendingButton = spinButton;
				runner.m_clickDone = false;
				yield return WaitFor(() => runner.m_clickDone, "the real Spin button click", InitTimeoutSeconds);
				yield return WaitFor(() => runner.m_recorder.SpinCompleted, "the spin to finish", LongTimeoutSeconds);
				yield return WaitFor(() => runner.m_recorder.PayoutFinished, "the reward payout to finish", LongTimeoutSeconds);
				for (int i = 0; i < SettleSteps; i++)
				{
					yield return new WaitForFixedUpdate();
				}
				runner.m_recorder.Mark("done");
				GrantedReward = runner.m_recorder.GrantedReward;
				runner.m_recorder.Finish();
			}

			private static Button FindSpinButton(GameObject root)
			{
				foreach (Button button in root.GetComponentsInChildren<Button>(true))
				{
					if (button.Action is LootWheelAction)
					{
						return button;
					}
				}
				return null;
			}

			private static bool TryClick(Button button)
			{
				Camera camera = Singleton<GuiManager>.Instance.FindCamera();
				Collider collider = button.GetComponent<Collider>();
				if (camera == null || collider == null)
				{
					return false;
				}
				Vector3 screen = camera.WorldToScreenPoint(collider.bounds.center);
				Widget hit = Singleton<GuiManager>.Instance.RayCastForTests(new Vector2(screen.x, screen.y));
				if (hit != button)
				{
					return false;
				}
				button.SendInput(new InputEvent(InputEvent.EventType.Press, screen));
				button.SendInput(new InputEvent(InputEvent.EventType.Release, screen));
				return true;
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

			public bool SpinCompleted { get; private set; }

			public bool PayoutFinished { get; private set; }

			public string GrantedReward { get; private set; }

			public string BeforeInventory { get; private set; }

			public string AfterInventory { get; private set; }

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
				wheel.SpinCompleted += OnSpinCompleted;
				wheel.PayoutFinished += OnPayoutFinished;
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

			private void OnSpinCompleted(LootWheel.WheelSlot slot)
			{
				SpinCompleted = true;
				BeforeInventory = InventorySnapshot();
				if (slot.PeekReward(out LootWheelRewards.LootWheelReward reward))
				{
					GrantedReward = reward.Type + ":" + reward.Amount;
				}
				else
				{
					GrantedReward = "none";
				}
				m_text.Append("S|reward|").Append(m_fixedIndex).Append('|').Append(GrantedReward).Append('\n');
			}

			private void OnPayoutFinished()
			{
				AfterInventory = InventorySnapshot();
				PayoutFinished = true;
			}

			private static string InventorySnapshot()
			{
				int desserts = 0;
				foreach (GameObject dessert in WPFMonoBehaviour.gameData.m_desserts)
				{
					desserts += GameProgress.DessertCount(dessert.name);
				}
				int parts = 0;
				foreach (BasePart.PartTier tier in Enum.GetValues(typeof(BasePart.PartTier)))
				{
					foreach (BasePart part in CustomizationManager.GetAllTierParts(tier, CustomizationManager.PartFlags.None))
					{
						if (CustomizationManager.IsPartUnlocked(part))
						{
							parts++;
						}
					}
				}
				return GameProgress.ScrapCount() + "|" + desserts + "|" + parts;
			}

			public void Finish()
			{
				m_wheel.SpinCompleted -= OnSpinCompleted;
				m_wheel.PayoutFinished -= OnPayoutFinished;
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
			var limit = new TestTimeout(timeout);
			while (!condition())
			{
				if (limit.Expired())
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
}
#endif
