using System;
using System.Collections;
using System.Collections.Generic;
using RiseAndSwine.Core;
using RiseAndSwine.Saves;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	public class WorkshopTutorial : WPFMonoBehaviour
	{
		// The workshop introduction popup is placed this far in front of the
		// workshop, on the z axis.
		private const float IntroductionDepth = 5f;

		// Where the pointer starts its swipe, measured straight down from the
		// button it presses: the scrap button and the crank lever.
		private const float AddScrapPointerStartDistance = 21f;

		private const float CrankLeverPointerStartDistance = 12f;

		// Pause before the pointer appears and starts moving.
		private const float PointerStartDelaySeconds = 0.1f;

		// How long the pointer takes to move up to the button.
		private const float PointerMoveSeconds = 2.5f;

		// Pause after the press is released, before the pointer hides and the
		// time line repeats.
		private const float PointerEndDelaySeconds = 0.75f;

		private void Awake()
		{
			stop = false;
			GameObject pointerObject = Instantiate<GameObject>(pointerPrefab);
			GameObject clickObject = Instantiate<GameObject>(clickPrefab);
			clickObject.SetActive(false);
			EventManager.Connect(this, new EventManager.OnEvent<WorkshopMenu.CraftingMachineEvent>(OnCraftingMachineEvent));
			WorkshopIntro.OnPressedOk += new Action(OnPopupWatched);
			pointer = new Tutorial.Pointer(pointerObject, clickObject);
			SetupTutorials();
		}

		private void OnDestroy()
		{
			WorkshopIntro.OnPressedOk -= new Action(OnPopupWatched);
			EventManager.Disconnect(new EventManager.OnEvent<WorkshopMenu.CraftingMachineEvent>(OnCraftingMachineEvent));
		}

		private void OnCraftingMachineEvent(WorkshopMenu.CraftingMachineEvent data)
		{
			switch (data.action)
			{
				case WorkshopMenu.CraftingMachineAction.Idle:
					machineReady = true;
					break;
				case WorkshopMenu.CraftingMachineAction.ResetScrap:
					if (mode != WorkshopTutorial.Mode.StartMachine)
					{
						return;
					}
					GameProgress.SetInt(ProgressKeys.WorkshopTutorial, 1, GameProgress.Location.Local);
					SwitchMode(WorkshopTutorial.Mode.ScrapInsert);
					break;
				case WorkshopMenu.CraftingMachineAction.AddScrap:
					if (mode != WorkshopTutorial.Mode.ScrapInsert)
					{
						return;
					}
					GameProgress.SetInt(ProgressKeys.WorkshopTutorial, 2, GameProgress.Location.Local);
					SwitchMode(WorkshopTutorial.Mode.StartMachine);
					break;
				case WorkshopMenu.CraftingMachineAction.CraftPart:
					if (mode != WorkshopTutorial.Mode.StartMachine)
					{
						return;
					}
					GameProgress.SetInt(ProgressKeys.WorkshopTutorial, (int)WorkshopTutorial.Mode.StartMachine, GameProgress.Location.Local);
					SwitchMode(WorkshopTutorial.Mode.Finished);
					break;
			}
		}

		private bool CanBegin()
		{
			return machineReady && popupWatched;
		}

		private void OnPopupWatched()
		{
			GameProgress.SetBool(ProgressKeys.WorkshopVisited, true, GameProgress.Location.Local);
			GameProgress.SetInt(ProgressKeys.WorkshopTutorial, 1, GameProgress.Location.Local);
			popupWatched = true;
		}

		private void SetupTutorials()
		{
			if (initialized)
			{
				return;
			}
			mode = (Mode)GameProgress.GetInt(ProgressKeys.WorkshopTutorial, 0, GameProgress.Location.Local, null);
			switch (mode)
			{
				case WorkshopTutorial.Mode.None:
					scrapInsertTutorial = ScrapInsertTutorial();
					startMachineTutorial = StartMachineTutorial();
					pointer.Show(false);
					if (!GameProgress.GetBool(ProgressKeys.WorkshopVisited, false, GameProgress.Location.Local, null))
					{
						GameObject introductionObject = Instantiate<GameObject>(WPFMonoBehaviour.gameData.m_workshopIntroduction);
						introductionObject.transform.position = new Vector3(0f, 0f, -IntroductionDepth);
					}
					else
					{
						OnPopupWatched();
					}
					StartCoroutine(WaitFor(() => machineReady && popupWatched, delegate
					{
						SwitchMode(WorkshopTutorial.Mode.ScrapInsert);
					}));
					break;
				case WorkshopTutorial.Mode.WatchPopup:
					scrapInsertTutorial = ScrapInsertTutorial();
					startMachineTutorial = StartMachineTutorial();
					pointer.Show(false);
					StartCoroutine(WaitFor(() => machineReady, delegate
					{
						SwitchMode(WorkshopTutorial.Mode.ScrapInsert);
					}));
					break;
				case WorkshopTutorial.Mode.ScrapInsert:
					scrapInsertTutorial = ScrapInsertTutorial();
					startMachineTutorial = StartMachineTutorial();
					pointer.Show(false);
					StartCoroutine(WaitFor(() => machineReady, delegate
					{
						SwitchMode(WorkshopTutorial.Mode.StartMachine);
					}));
					break;
				case WorkshopTutorial.Mode.StartMachine:
					Destroy(gameObject);
					break;
			}
			initialized = true;
		}

		private Tutorial.PointerTimeLine ScrapInsertTutorial()
		{
			Tutorial.PointerTimeLine pointerTimeLine = new Tutorial.PointerTimeLine(pointer);
			GameObject addScrapButton = GameObject.Find("AddScrap");
			List<Vector3> pointerPath = new List<Vector3>();
			pointerPath.Add(addScrapButton.transform.position + AddScrapPointerStartDistance * Vector3.down);
			pointerPath.Add(addScrapButton.transform.position);
			pointerTimeLine.AddEvent(new Tutorial.PointerTimeLine.Wait(PointerStartDelaySeconds));
			pointerTimeLine.AddEvent(new Tutorial.PointerTimeLine.Move(pointerPath, PointerMoveSeconds));
			pointerTimeLine.AddEvent(new Tutorial.PointerTimeLine.Press());
			pointerTimeLine.AddEvent(new Tutorial.PointerTimeLine.Wait(0.5f));
			pointerTimeLine.AddEvent(new Tutorial.PointerTimeLine.Release());
			pointerTimeLine.AddEvent(new Tutorial.PointerTimeLine.Wait(PointerEndDelaySeconds));
			pointerTimeLine.AddEvent(new Tutorial.PointerTimeLine.Hide());
			return pointerTimeLine;
		}

		private Tutorial.PointerTimeLine StartMachineTutorial()
		{
			Tutorial.PointerTimeLine pointerTimeLine = new Tutorial.PointerTimeLine(pointer);
			GameObject crankLever = GameObject.Find("CrankLever");
			List<Vector3> pointerPath = new List<Vector3>();
			pointerPath.Add(crankLever.transform.position + CrankLeverPointerStartDistance * Vector3.down);
			pointerPath.Add(crankLever.transform.position);
			pointerTimeLine.AddEvent(new Tutorial.PointerTimeLine.Wait(PointerStartDelaySeconds));
			pointerTimeLine.AddEvent(new Tutorial.PointerTimeLine.Move(pointerPath, PointerMoveSeconds));
			pointerTimeLine.AddEvent(new Tutorial.PointerTimeLine.Press());
			pointerTimeLine.AddEvent(new Tutorial.PointerTimeLine.Wait(0.5f));
			pointerTimeLine.AddEvent(new Tutorial.PointerTimeLine.Release());
			pointerTimeLine.AddEvent(new Tutorial.PointerTimeLine.Wait(PointerEndDelaySeconds));
			pointerTimeLine.AddEvent(new Tutorial.PointerTimeLine.Hide());
			return pointerTimeLine;
		}

		private void Update()
		{
			if (playing)
			{
				timeLine.Update();
			}
			if (stop && timeLine.IsFinished())
			{
				playing = false;
			}
			if (playing && timeLine.IsFinished())
			{
				timeLine.Start();
			}
			if (!playing)
			{
				pointer.Show(false);
			}
		}

		private void SwitchMode(Mode mode)
		{
			if (this.mode == mode)
			{
				return;
			}
			this.mode = mode;
			if (mode != WorkshopTutorial.Mode.ScrapInsert)
			{
				if (mode != WorkshopTutorial.Mode.StartMachine)
				{
					if (mode == WorkshopTutorial.Mode.Finished)
					{
						playing = false;
					}
				}
				else
				{
					timeLine = startMachineTutorial;
					timeLine.Start();
					playing = true;
				}
			}
			else
			{
				timeLine = scrapInsertTutorial;
				timeLine.Start();
				playing = true;
			}
		}

		private IEnumerator WaitFor(Func<bool> wait, Action exec)
		{
			while (!wait())
			{
				yield return null;
			}
			if (exec != null)
			{
				exec();
			}
			yield break;
		}

		[SerializeField]
		public GameObject pointerPrefab;

		[SerializeField]
		public GameObject clickPrefab;

		private Tutorial.Pointer pointer;

		private Tutorial.PointerTimeLine scrapInsertTutorial;

		private Tutorial.PointerTimeLine startMachineTutorial;

		private Tutorial.PointerTimeLine timeLine;

		private Mode mode;

		private bool playing;

		private bool initialized;

		private bool stop;

		private bool popupWatched;

		private bool machineReady;

		private enum Mode
		{
			None,
			WatchPopup,
			ScrapInsert,
			StartMachine,
			Finished
		}
	}
}
