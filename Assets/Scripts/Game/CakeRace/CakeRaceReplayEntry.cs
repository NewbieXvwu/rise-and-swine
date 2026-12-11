using RiseAndSwine.CakeRace;
using RiseAndSwine.Localization;
using RiseAndSwine.Online;
using TMPro;
using UnityEngine;

namespace RiseAndSwine.CakeRace
{
	public class CakeRaceReplayEntry : MonoBehaviour
	{
		// A replay entry shows five cakes.
		private const int CakeCount = 5;

		private void Awake()
		{
			Transform found = base.transform.Find("TrackLabel");
			if (found != null)
			{
				trackLabel = found.GetComponentsInChildren<TMP_Text>();
			}
			else
			{
				Debug.LogError("CakeRaceReplayEntry: no TrackLabel child", this);
			}
			found = base.transform.Find("ScoreLabel");
			if (found != null)
			{
				scoreLabel = found.GetComponentsInChildren<TMP_Text>();
			}
			else
			{
				Debug.LogError("CakeRaceReplayEntry: no ScoreLabel child", this);
			}
			found = base.transform.Find("KingsFavorite/KingsFavoriteActive");
			if (found != null)
			{
				kingsFavoriteIcon = found.GetComponent<Renderer>();
			}
			else
			{
				Debug.LogError("CakeRaceReplayEntry: no KingsFavorite/KingsFavoriteActive child", this);
			}
			found = base.transform.Find("CakeGrid");
			if (found != null)
			{
				cakes = new Renderer[CakeCount];
				for (int i = 0; i < CakeCount; i++)
				{
					string cakeName = string.Format("Cake{0}", i + 1);
					Transform cakeTransform = found.Find(cakeName);
					if (cakeTransform != null)
					{
						cakes[i] = cakeTransform.GetComponent<Renderer>();
					}
					else
					{
						Debug.LogError("CakeRaceReplayEntry: no CakeGrid/" + cakeName + " child", this);
					}
				}
			}
			else
			{
				Debug.LogError("CakeRaceReplayEntry: no CakeGrid child", this);
			}
		}

		public void SetDialog(LeaderboardDialog parentDialog)
		{
			dialog = parentDialog;
		}

		public void SetInfo(int track, CakeRaceReplay replay)
		{
			if (replay == null || !replay.IsValid)
			{
				SetInfo(track, 0, 0, false);
				return;
			}
			int score = CakeRaceReplay.TotalScore(replay);
			int collectedCakeCount = replay.GetCollectedCakeCount();
			if (replay.GetCakeCollectTime(-1) >= 0)
			{
				collectedCakeCount--;
			}
			SetInfo(track, score, collectedCakeCount, replay.HasKingsFavoritePart);
		}

		public void SetInfo(int track, int score, int cakeCount, bool kingsFavorite)
		{
			TextMeshHelper.UpdateTextMeshes(trackLabel, string.Format("{0}", track + 1), false);
			TextMeshHelper.UpdateTextMeshes(scoreLabel, (score > 0) ? string.Format("{0:n0}", score) : "-", false);
			kingsFavoriteIcon.enabled = kingsFavorite;
			for (int i = 0; i < cakes.Length; i++)
			{
				cakes[i].enabled = (i < cakeCount);
			}
		}

		private LeaderboardDialog dialog;

		private TMP_Text[] trackLabel;

		private TMP_Text[] scoreLabel;

		private Renderer[] cakes;

		private Renderer kingsFavoriteIcon;
	}
}
