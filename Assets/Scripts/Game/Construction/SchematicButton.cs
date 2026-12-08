using System.Collections;
using System.Collections.Generic;
using RiseAndSwine.CakeRace;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Modding;
using RiseAndSwine.Saves;
using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Construction
{
	public class SchematicButton : SliderButton
	{
		private static LevelManager LevelManager
		{
			get
			{
				return (!(SchematicButton.levelManager != null)) ? (SchematicButton.levelManager = FindAnyObjectByType<LevelManager>()) : SchematicButton.levelManager;
			}
		}

		public static string LastLoadedSlotKey
		{
			get
			{
				if (SchematicButton.LevelManager.CurrentGameMode is CakeRaceMode)
				{
					return ProgressKeys.CakeRaceLastLoadedContraptionSlot(Singleton<GameManager>.Instance.CurrentSceneName);
				}
				return ProgressKeys.LastLoadedContraptionSlot(Singleton<GameManager>.Instance.CurrentSceneName);
			}
		}

		public bool ToolboxOpen
		{
			get
			{
				return isButtonOut;
			}
		}

		protected override void Start()
		{
			base.Start();
			if (SchematicButton.LevelManager != null && !SchematicButton.LevelManager.IsSandbox)
			{
				return;
			}
			origPositions = new List<Vector3>();
			targetPositions = new List<Vector3>();
			foreach (GameObject gameObject in toggleList)
			{
				origPositions.Add(gameObject.transform.position);
				targetPositions.Add(gameObject.transform.position + new Vector3(0f, 5f));
			}
			for (int i = 0; i < SLOT_COUNT; i++)
			{
				Transform transform = base.transform.FindChildRecursively(string.Format("Slot{0:00}", i + 1));
				if (!(transform == null))
				{
					Transform transform2 = transform.Find("SlotSelected");
					if (!(transform2 == null))
					{
						selectedSlotSprites.Add(transform2);
						transform2.GetComponent<Renderer>().enabled = false;
					}
					else
					{
						Debug.LogError("SchematicButton: " + transform.name + " has no SlotSelected child", this);
					}
				}
				else
				{
					Debug.LogError(string.Format("SchematicButton: no Slot{0:00} child", i + 1), this);
				}
			}
			if (!GameProgress.HasKey(SchematicButton.LastLoadedSlotKey, GameProgress.Location.Local, null))
			{
				GameProgress.SetInt(SchematicButton.LastLoadedSlotKey, 0, GameProgress.Location.Local);
			}
		}

		private void OnEnable()
		{
			button.transform.Find("Gear").transform.rotation = Quaternion.identity;
			isButtonOut = (lastIsPlaying = (coroutineRunning = false));
			EnableRendererRecursively(gameObject, false);
			ActivateToggleList(true);
			if (toggleList != null && origPositions != null)
			{
				for (int i = 0; i < toggleList.Count; i++)
				{
					toggleList[i].transform.position = origPositions[i];
				}
			}
			EventManager.Connect(new EventManager.OnEvent<UIEvent>(OnReceivedEvent));
		}

		private void OnDisable()
		{
			for (int i = 0; i < transform.childCount; i++)
			{
				Transform child = transform.GetChild(i);
				Vector3 localPosition = child.localPosition;
				localPosition.x = (localPosition.y = 0f);
				child.localPosition = localPosition;
				child.localRotation = Quaternion.identity;
				child.localScale = Vector3.one * 0.2f;
			}
			EventManager.Disconnect(new EventManager.OnEvent<UIEvent>(OnReceivedEvent));
		}

		private void OnReceivedEvent(UIEvent data)
		{
			if (SchematicButton.LevelManager != null && !SchematicButton.LevelManager.IsSandbox)
			{
				return;
			}
			int num = -1;
			UIEvent.Type type = data.type;
			if (type != UIEvent.Type.LoadContraptionSlot1)
			{
				if (type != UIEvent.Type.LoadContraptionSlot2)
				{
					if (type == UIEvent.Type.LoadContraptionSlot3)
					{
						num = 2;
					}
				}
				else
				{
					num = 1;
				}
			}
			else
			{
				num = 0;
			}
			if (num >= 0)
			{
				GameProgress.SetInt(SchematicButton.LastLoadedSlotKey, num, GameProgress.Location.Local);
				for (int i = 0; i < selectedSlotSprites.Count; i++)
				{
					selectedSlotSprites[i].GetComponent<Renderer>().enabled = (num == i);
				}
			}
		}

		public void OnPressed()
		{
			if (GetComponent<AnimationPlayback>().IsPlaying || coroutineRunning)
			{
				return;
			}
			EnableRendererRecursively(gameObject, true);
			int @int = GameProgress.GetInt(SchematicButton.LastLoadedSlotKey, 0, GameProgress.Location.Local, null);
			for (int i = 0; i < selectedSlotSprites.Count; i++)
			{
				selectedSlotSprites[i].GetComponent<Renderer>().enabled = (@int == i);
			}
			bool flag = isButtonOut;
			InitPlaybackStates(flag, new PlaybackState[]
			{
				GetComponent<AnimationPlayback>()["SchematicsButtonSlide"],
				button.GetComponent<AnimationPlayback>()["ToolBoxButton"]
			});
			button.GetComponent<AnimationPlayback>().Play();
			GetComponent<AnimationPlayback>().Play();
			isButtonOut = !isButtonOut;
			if (isButtonOut)
			{
			}
			for (int j = 0; j < toggleList.Count; j++)
			{
				if (flag)
				{
					StartCoroutine(MoveObject(toggleList[j].transform, origPositions[j]));
				}
				else
				{
					StartCoroutine(MoveObject(toggleList[j].transform, targetPositions[j]));
				}
			}
		}

		private void Update()
		{
			if (!GetComponent<AnimationPlayback>().IsPlaying && lastIsPlaying && !isButtonOut)
			{
				ActivateToggleList(true);
			}
			if (m_openList)
			{
				OnPressed();
				m_openList = false;
			}
			lastIsPlaying = GetComponent<AnimationPlayback>().IsPlaying;
		}

		private void ActivateToggleList(bool state)
		{
			foreach (GameObject gameObject in toggleList)
			{
				gameObject.SetActive(state);
			}
		}

		private void InitPlaybackStates(bool reverse, params PlaybackState[] states)
		{
			foreach (PlaybackState state in states)
			{
				state.Speed = (float)((!reverse) ? 1 : -1);
				state.Time = ((!reverse) ? 0f : state.Length);
			}
		}

		private void EnableRendererRecursively(GameObject obj, bool enable)
		{
			if (obj.GetComponent<Renderer>())
			{
				obj.GetComponent<Renderer>().enabled = enable;
			}
			if (obj.GetComponent<Collider>())
			{
				obj.GetComponent<Collider>().enabled = enable;
			}
			for (int i = 0; i < obj.transform.childCount; i++)
			{
				EnableRendererRecursively(obj.transform.GetChild(i).gameObject, enable);
			}
		}

		public void OpenMenu()
		{
			ActivateToggleList(true);
		}

		private IEnumerator MoveObject(Transform tf, Vector3 targetPos)
		{
			coroutineRunning = true;
			Vector3 startPos = tf.position;
			float step = 0f;
			while (step < 1f)
			{
				tf.position = Vector3.Lerp(startPos, targetPos, step);
				step += hideSpeed * Time.deltaTime;
				yield return null;
			}
			tf.position = targetPos;
			coroutineRunning = false;
			yield break;
		}

		public float hideSpeed;

		public List<GameObject> toggleList = new List<GameObject>();

		public GameObject button;

		private bool isButtonOut;

		private bool lastIsPlaying;

		private bool coroutineRunning;

		private List<Vector3> origPositions;

		private List<Vector3> targetPositions;

		private List<Transform> selectedSlotSprites = new List<Transform>();

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			SchematicButton.levelManager = null;
		}

		private static LevelManager levelManager;

		private readonly int SLOT_COUNT = 3;

		private bool m_openList;
	}
}
