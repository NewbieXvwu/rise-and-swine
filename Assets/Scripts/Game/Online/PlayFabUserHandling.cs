using System;
using System.Collections.Generic;
using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.Online
{
	public class PlayFabUserHandling : MonoBehaviour
	{
		// One replay key per weekly cake race track.
		private const int WeeklyTrackCount = 7;

		private void Awake()
		{
			replayKeyCache = new List<string>();
			for (int i = 0; i < WeeklyTrackCount; i++)
			{
				replayKeyCache.Add(string.Format("replay_track_{0}", i));
			}
		}

		public void GetUserReplays(string playfabID, Action<Dictionary<string, string>> cb, Action<string> errorCb)
		{
			StartCoroutine(Singleton<PlayFabManager>.Instance.Rest.GetUserData(playfabID, replayKeyCache, cb, errorCb));
		}

		private List<string> replayKeyCache;
	}
}
