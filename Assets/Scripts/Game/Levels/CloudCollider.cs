using System.Collections;
using System.Collections.Generic;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Parts;
using UnityEngine;

namespace RiseAndSwine.Levels
{
	/// <summary>The clouds below a level: the first time a part touches them, its whole connected group is marked, the pig in it stops holding the camera, and, if the collider has an effect, the fall plays and the game returns to the build screen five seconds later.</summary>
	public class CloudCollider : WPFMonoBehaviour
	{
		// Seconds before the level goes back to the build screen.
		private const float BackToBuildingDelay = 5f;

		private void Start()
		{
			EventManager.Connect(this, new EventManager.OnEvent<GameStateChanged>(OnGameStateChanged));
		}

		private void OnDestroy()
		{
			EventManager.Disconnect(new EventManager.OnEvent<GameStateChanged>(OnGameStateChanged));
		}

		private void OnGameStateChanged(GameStateChanged newState)
		{
			if (newState.state == LevelManager.GameState.Running)
			{
				visitedContraptionPartList = new List<BasePart>();
			}
		}

		private void OnTriggerEnter(Collider other)
		{
			BasePart component = other.GetComponent<BasePart>();
			if (!component)
			{
				return;
			}
			if (visitedContraptionPartList.Contains(component))
			{
				return;
			}
			if (component.Id == PartIds.Pig)
			{
				pig = (Pig)component;
			}
			WPFMonoBehaviour.levelManager.ContraptionRunning.FinishConnectedComponentSearch();
			List<BasePart> parts = WPFMonoBehaviour.levelManager.ContraptionRunning.Parts;
			for (int i = 0; i < parts.Count; i++)
			{
				BasePart basePart = parts[i];
				if (basePart && basePart.ConnectedComponent == component.ConnectedComponent)
				{
					visitedContraptionPartList.Add(basePart);
					if (basePart.Id == PartIds.Pig)
					{
						pig = (Pig)basePart;
					}
				}
			}
			visitedContraptionPartList.Add(component);
			if (pig != null)
			{
				pig.CheckCameraLimits = false;
			}
			if (particleEffect)
			{
				WPFMonoBehaviour.effectManager.CreateParticles(particleEffect, component.transform.position, true);
				Singleton<AudioManager>.Instance.SpawnOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.pigFall, other.transform.position);
				StartCoroutine(DelayedToBuilding(BackToBuildingDelay));
			}
		}

		private IEnumerator DelayedToBuilding(float duration)
		{
			yield return new WaitForSeconds(duration);
			if (pig != null)
			{
				pig.CheckCameraLimits = true;
			}
			yield break;
		}

		public GameObject particleEffect;

		private List<BasePart> visitedContraptionPartList;

		private Pig pig;
	}
}
