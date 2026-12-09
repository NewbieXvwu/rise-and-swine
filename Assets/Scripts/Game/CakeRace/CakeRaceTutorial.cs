using System.Collections.Generic;
using RiseAndSwine.Core;
using RiseAndSwine.Menus;
using RiseAndSwine.Saves;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.CakeRace
{
	public class CakeRaceTutorial : MonoBehaviour
	{
		// How far below its target the pointer starts: further for the
		// buttons than for a crate slot.
		private const float ButtonPointerStartDistance = 15f;

		private const float SlotPointerStartDistance = 10f;

		// Timeline of each pointer hint, in seconds: a short pause, the move
		// up to the target, and the pause after the release before it hides.
		private const float PointerStartDelay = 0.1f;

		private const float PointerMoveSeconds = 2.5f;

		private const float PointerHideDelay = 0.75f;

		private bool StartTutorialShown
		{
			get
			{
				return GameProgress.GetBool(ProgressKeys.CakeRaceStartTutorialShown, false, GameProgress.Location.Local, null);
			}
			set
			{
				GameProgress.SetBool(ProgressKeys.CakeRaceStartTutorialShown, value, GameProgress.Location.Local);
			}
		}

		private bool LootCrateTutorialShown
		{
			get
			{
				return GameProgress.GetBool(ProgressKeys.LootCrateTutorialShown, false, GameProgress.Location.Local, null);
			}
			set
			{
				GameProgress.SetBool(ProgressKeys.LootCrateTutorialShown, value, GameProgress.Location.Local);
			}
		}

		private bool BeginOpeningTutorialShown
		{
			get
			{
				return GameProgress.GetBool(ProgressKeys.BeginOpeningTutorialShown, false, GameProgress.Location.Local, null);
			}
			set
			{
				GameProgress.SetBool(ProgressKeys.BeginOpeningTutorialShown, value, GameProgress.Location.Local);
			}
		}

		private void Awake()
		{
			if (StartTutorialShown && LootCrateTutorialShown && BeginOpeningTutorialShown)
			{
				Destroy(gameObject);
			}
			else
			{
				GameObject pointerObject = Instantiate<GameObject>(m_pointerPrefab);
				LayerHelper.SetSortingLayer(pointerObject, "Popup", true);
				LayerHelper.SetOrderInLayer(pointerObject, 0, true);
				GameObject clickObject = Instantiate<GameObject>(m_clickPrefab);
				LayerHelper.SetSortingLayer(clickObject, "Popup", true);
				LayerHelper.SetOrderInLayer(clickObject, 0, true);
				clickObject.SetActive(false);
				m_pointer = new Tutorial.Pointer(pointerObject, clickObject);
				SetActive(false);
			}
		}

		private void Start()
		{
			if (!StartTutorialShown)
			{
				StartTutorial();
				StartTutorialShown = true;
			}
			else if (!LootCrateTutorialShown && CakeRaceMenu.WinCount > 0)
			{
				LootCrateTutorial();
				LootCrateTutorialShown = true;
			}
		}

		private void Update()
		{
			if (m_active && m_currentTutorial != null)
			{
				m_currentTutorial.Update();
				if (m_currentTutorial.IsFinished())
				{
					m_currentTutorial.Start();
				}
			}
		}

		private void StartTutorial()
		{
			if (StartTutorialShown)
			{
				return;
			}
			m_currentTutorial = CreateStartTutorial();
			m_currentTutorial.Start();
			SetActive(true);
		}

		private void LootCrateTutorial()
		{
			if (LootCrateTutorialShown)
			{
				return;
			}
			m_currentTutorial = CreateLootCrateTutorial(m_lootCrateSlots.FindChildRecursively("Slot1"));
			m_currentTutorial.Start();
			SetActive(true);
		}

		public void OpenCrateTutorial(Transform buttonTf)
		{
			if (BeginOpeningTutorialShown)
			{
				return;
			}
			m_currentTutorial = CreateOpeningTutorial(buttonTf);
			m_currentTutorial.Start();
			SetActive(true);
		}

		public void SetActive(bool active)
		{
			m_active = active;
			m_pointer.Show(active);
		}

		private Tutorial.PointerTimeLine CreateStartTutorial()
		{
			Tutorial.PointerTimeLine pointerTimeLine = new Tutorial.PointerTimeLine(m_pointer);
			List<Vector3> waypoints = new List<Vector3>();
			waypoints.Add(m_findOpponentButton.position + ButtonPointerStartDistance * Vector3.down + Vector3.back);
			waypoints.Add(m_findOpponentButton.position + Vector3.back);
			pointerTimeLine.AddEvent(new Tutorial.PointerTimeLine.Wait(PointerStartDelay));
			pointerTimeLine.AddEvent(new Tutorial.PointerTimeLine.Move(waypoints, PointerMoveSeconds));
			pointerTimeLine.AddEvent(new Tutorial.PointerTimeLine.Press());
			pointerTimeLine.AddEvent(new Tutorial.PointerTimeLine.Wait(0.5f));
			pointerTimeLine.AddEvent(new Tutorial.PointerTimeLine.Release());
			pointerTimeLine.AddEvent(new Tutorial.PointerTimeLine.Wait(PointerHideDelay));
			pointerTimeLine.AddEvent(new Tutorial.PointerTimeLine.Hide());
			return pointerTimeLine;
		}

		private Tutorial.PointerTimeLine CreateLootCrateTutorial(Transform slotTf)
		{
			Tutorial.PointerTimeLine pointerTimeLine = new Tutorial.PointerTimeLine(m_pointer);
			List<Vector3> waypoints = new List<Vector3>();
			waypoints.Add(slotTf.position + SlotPointerStartDistance * Vector3.down + Vector3.back);
			waypoints.Add(slotTf.position + Vector3.back);
			pointerTimeLine.AddEvent(new Tutorial.PointerTimeLine.Wait(PointerStartDelay));
			pointerTimeLine.AddEvent(new Tutorial.PointerTimeLine.Move(waypoints, PointerMoveSeconds));
			pointerTimeLine.AddEvent(new Tutorial.PointerTimeLine.Press());
			pointerTimeLine.AddEvent(new Tutorial.PointerTimeLine.Wait(0.5f));
			pointerTimeLine.AddEvent(new Tutorial.PointerTimeLine.Release());
			pointerTimeLine.AddEvent(new Tutorial.PointerTimeLine.Wait(PointerHideDelay));
			pointerTimeLine.AddEvent(new Tutorial.PointerTimeLine.Hide());
			return pointerTimeLine;
		}

		private Tutorial.PointerTimeLine CreateOpeningTutorial(Transform buttonTf)
		{
			Tutorial.PointerTimeLine pointerTimeLine = new Tutorial.PointerTimeLine(m_pointer);
			List<Vector3> waypoints = new List<Vector3>();
			waypoints.Add(buttonTf.position + ButtonPointerStartDistance * Vector3.down + Vector3.back);
			waypoints.Add(buttonTf.position + Vector3.back);
			pointerTimeLine.AddEvent(new Tutorial.PointerTimeLine.Wait(PointerStartDelay));
			pointerTimeLine.AddEvent(new Tutorial.PointerTimeLine.Move(waypoints, PointerMoveSeconds));
			pointerTimeLine.AddEvent(new Tutorial.PointerTimeLine.Press());
			pointerTimeLine.AddEvent(new Tutorial.PointerTimeLine.Wait(0.5f));
			pointerTimeLine.AddEvent(new Tutorial.PointerTimeLine.Release());
			pointerTimeLine.AddEvent(new Tutorial.PointerTimeLine.Wait(PointerHideDelay));
			pointerTimeLine.AddEvent(new Tutorial.PointerTimeLine.Hide());
			return pointerTimeLine;
		}

		[FormerlySerializedAs("pointerPrefab")]
		[SerializeField]
		private GameObject m_pointerPrefab;

		[FormerlySerializedAs("clickPrefab")]
		[SerializeField]
		private GameObject m_clickPrefab;

		[FormerlySerializedAs("findOpponentButton")]
		[SerializeField]
		private Transform m_findOpponentButton;

		[FormerlySerializedAs("lootCrateSlots")]
		[SerializeField]
		private Transform m_lootCrateSlots;

		private Tutorial.Pointer m_pointer;

		private bool m_active;

		private Tutorial.PointerTimeLine m_currentTutorial;
	}
}
