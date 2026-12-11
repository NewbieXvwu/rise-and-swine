using RiseAndSwine.Core;
using RiseAndSwine.Saves;
using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	public class KingPigFeedButton : Button
	{
		// Where the button's badge sits.
		private const float BadgeOffset = 1.1f;

		public static int LastDessertCount
		{
			get
			{
				return GameProgress.GetInt(ProgressKeys.LastDessertCount, 0, GameProgress.Location.Local, null);
			}
			set
			{
				GameProgress.SetInt(ProgressKeys.LastDessertCount, value, GameProgress.Location.Local);
			}
		}

		protected override void ButtonAwake()
		{
			CheckWiggle();
			EventManager.Connect(this, new EventManager.OnEvent<UIEvent>(OnUIEvent));
		}

		private void OnDestroy()
		{
			EventManager.Disconnect(new EventManager.OnEvent<UIEvent>(OnUIEvent));
		}

		private void CheckWiggle()
		{
			bool chiefPigExploded = GameProgress.GetBool(ProgressKeys.ChiefPigExploded, false, GameProgress.Location.Local, null);
			bool kingPigVisited = GameProgress.GetBool(ProgressKeys.KingPigVisited, false, GameProgress.Location.Local, null);
			if (!Singleton<BuildCustomizationLoader>.Instance.IsChina)
			{
				gameObject.SetActive(chiefPigExploded);
			}
			if (!kingPigVisited || (HasDesserts() && KingPigFeedButton.LastDessertCount != KingPigFeedButton.CurrentDessertCount()))
			{
				Wiggle();
			}
		}

		private bool HasDesserts()
		{
			for (int i = 0; i < WPFMonoBehaviour.gameData.m_desserts.Count; i++)
			{
				if (GameProgress.DessertCount(WPFMonoBehaviour.gameData.m_desserts[i].name) > 0)
				{
					return true;
				}
			}
			return false;
		}

		public static int CurrentDessertCount()
		{
			int dessertCount = 0;
			for (int i = 0; i < WPFMonoBehaviour.gameData.m_desserts.Count; i++)
			{
				dessertCount += GameProgress.DessertCount(WPFMonoBehaviour.gameData.m_desserts[i].name);
			}
			return dessertCount;
		}

		private void Wiggle()
		{
			if (newTag != null && !wiggling)
			{
				GameObject newTagObject = Instantiate<GameObject>(newTag);
				newTagObject.transform.parent = transform;
				newTagObject.transform.localPosition = new Vector3(BadgeOffset, BadgeOffset, -1f);
				wiggling = true;
			}
		}

		protected override void OnActivate()
		{
			GameProgress.SetBool(ProgressKeys.KingPigVisited, true, GameProgress.Location.Local);
			Singleton<GameManager>.Instance.LoadKingPigFeed(false);
		}

		private void OnUIEvent(UIEvent data)
		{
			if (data.type == UIEvent.Type.ClosedLootWheel)
			{
				CheckWiggle();
			}
		}

		[SerializeField]
		private GameObject newTag;

		private bool wiggling;
	}
}
