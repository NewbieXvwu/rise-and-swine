using System;
using System.Collections;
using RiseAndSwine.Modding;
using RiseAndSwine.Replay;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using RiseAndSwine.Audio;
using RiseAndSwine.CakeRace;
using RiseAndSwine.Cameras;
using RiseAndSwine.Construction;
using RiseAndSwine.Core;
using RiseAndSwine.Menus;
using RiseAndSwine.Messages;
using RiseAndSwine.Online;
using RiseAndSwine.Parts;
using RiseAndSwine.Presentation;
using RiseAndSwine.Saves;
using RiseAndSwine.Store;
using RiseAndSwine.Ui;
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;
using UnityEngine.Serialization;

namespace RiseAndSwine.Levels
{
	public sealed partial class LevelManager
	{
		private void ReceiveDessertCollected(Dessert.DessertCollectedEvent eventData)
		{
			GameProgress.AddDesserts(eventData.dessert.saveId, 1);
			m_collectedDessertsCount++;
			string placementKey = ProgressKeys.DessertPlacement(Singleton<GameManager>.Instance.CurrentSceneName);
			if (m_usedDessertPlaces.Remove(eventData.dessert.place.name))
			{
				string placementValue = string.Empty;
				if (m_usedDessertPlaces.Count > 0)
				{
					int placementIndex = 0;
					string[] placements = new string[m_usedDessertPlaces.Count];
					foreach (KeyValuePair<string, string> placementPair in m_usedDessertPlaces)
					{
						placements[placementIndex] = placementPair.Key + ":" + placementPair.Value;
						placementIndex++;
					}
					placementValue = string.Join(";", placements);
				}
				GameProgress.SetString(placementKey, placementValue, GameProgress.Location.Local);
			}
		}

		public bool LoadDessertsPlacement(GameObject dessertPlacesRoot)
		{
			if (dessertPlacesRoot == null)
			{
				return false;
			}
			string placementKey = ProgressKeys.DessertPlacement(Singleton<GameManager>.Instance.CurrentSceneName);
			m_usedDessertPlaces.Clear();
			string storedPlacements = GameProgress.GetString(placementKey, null, GameProgress.Location.Local, null);
			if (string.IsNullOrEmpty(storedPlacements))
			{
				return false;
			}
			string[] placementEntries = storedPlacements.Split(new char[]
			{
				';'
			});
			if (placementEntries == null || placementEntries.Length <= 0)
			{
				return false;
			}
			DessertPlacePair[] pairs = new DessertPlacePair[placementEntries.Length];
			int pairCount = 0;
			for (int entryIndex = 0; entryIndex < placementEntries.Length; entryIndex++)
			{
				string[] placementParts = placementEntries[entryIndex].Split(new char[]
				{
					':'
				}, 2);
				if (placementParts == null || placementParts.Length < 2 || string.IsNullOrEmpty(placementParts[0]) || string.IsNullOrEmpty(placementParts[1]))
				{
					m_usedDessertPlaces.Clear();
					return false;
				}
				Transform placeTransform = dessertPlacesRoot.transform.Find(placementParts[0]);
				GameObject dessertPrefab = WPFMonoBehaviour.gameData.m_desserts.Find((GameObject dessert) => dessert != null && dessert.GetComponent<Dessert>().saveId == placementParts[1]);
				if (!(placeTransform != null) || !(dessertPrefab != null))
				{
					m_usedDessertPlaces.Clear();
					return false;
				}
				pairs[pairCount].Dessert = dessertPrefab;
				pairs[pairCount].Place = placeTransform;
				pairCount++;
				m_usedDessertPlaces.Add(placementParts[0], placementParts[1]);
			}
			for (int pairIndex = 0; pairIndex < pairCount; pairIndex++)
			{
				GameObject dessertPrefab = pairs[pairIndex].Dessert;
				Transform placeTransform = pairs[pairIndex].Place;
				GameObject dessertInstance = Instantiate<GameObject>(dessertPrefab, placeTransform.position, placeTransform.rotation);
				dessertInstance.name = dessertPrefab.name;
				dessertInstance.GetComponent<Dessert>().place = placeTransform.GetComponent<DessertPlace>();
			}
			return true;
		}
	}
}
