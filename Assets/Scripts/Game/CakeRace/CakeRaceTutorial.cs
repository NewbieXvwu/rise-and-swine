using System.Collections.Generic;
using RiseAndSwine.Core;
using RiseAndSwine.Menus;
using RiseAndSwine.Saves;
using UnityEngine;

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
				GameObject pointerObject = Instantiate<GameObject>(pointerPrefab);
				LayerHelper.SetSortingLayer(pointerObject, "Popup", true);
				LayerHelper.SetOrderInLayer(pointerObject, 0, true);
				GameObject clickObject = Instantiate<GameObject>(clickPrefab);
				LayerHelper.SetSortingLayer(clickObject, "Popup", true);
				LayerHelper.SetOrderInLayer(clickObject, 0, true);
				clickObject.SetActive(false);
				pointer = new Tutorial.Pointer(pointerObject, clickObject);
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
			if (active && currentTutorial != null)
			{
				currentTutorial.Update();
				if (currentTutorial.IsFinished())
				{
					currentTutorial.Start();
				}
			}
		}

		private void StartTutorial()
		{
			if (StartTutorialShown)
			{
				return;
			}
			currentTutorial = CreateStartTutorial();
			currentTutorial.Start();
			SetActive(true);
		}

		private void LootCrateTutorial()
		{
			if (LootCrateTutorialShown)
			{
				return;
			}
			currentTutorial = CreateLootCrateTutorial(lootCrateSlots.FindChildRecursively("Slot1"));
			currentTutorial.Start();
			SetActive(true);
		}

		public void OpenCrateTutorial(Transform buttonTf)
		{
			if (BeginOpeningTutorialShown)
			{
				return;
			}
			currentTutorial = CreateOpeningTutorial(buttonTf);
			currentTutorial.Start();
			SetActive(true);
		}

		public void SetActive(bool active)
		{
			this.active = active;
			pointer.Show(active);
		}

		private Tutorial.PointerTimeLine CreateStartTutorial()
		{
			Tutorial.PointerTimeLine pointerTimeLine = new Tutorial.PointerTimeLine(pointer);
			List<Vector3> waypoints = new List<Vector3>();
			waypoints.Add(findOpponentButton.position + ButtonPointerStartDistance * Vector3.down + Vector3.back);
			waypoints.Add(findOpponentButton.position + Vector3.back);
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
			Tutorial.PointerTimeLine pointerTimeLine = new Tutorial.PointerTimeLine(pointer);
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
			Tutorial.PointerTimeLine pointerTimeLine = new Tutorial.PointerTimeLine(pointer);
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

		[SerializeField]
		private GameObject pointerPrefab;

		[SerializeField]
		private GameObject clickPrefab;

		[SerializeField]
		private Transform findOpponentButton;

		[SerializeField]
		private Transform lootCrateSlots;

		private Tutorial.Pointer pointer;

		private bool active;

		private Tutorial.PointerTimeLine currentTutorial;
	}
}
