using System;
using System.Collections.Generic;
using UnityEngine;

public class PlayFabUserHandling : MonoBehaviour
{
	private void Awake()
	{
		this.replayKeyCache = new List<string>();
		for (int i = 0; i < 7; i++)
		{
			this.replayKeyCache.Add(string.Format("replay_track_{0}", i));
		}
	}

	public void GetUserReplays(string playfabID, Action<Dictionary<string, string>> cb, Action<string> errorCb)
	{
		base.StartCoroutine(Singleton<PlayFabManager>.Instance.Rest.GetUserData(playfabID, this.replayKeyCache, cb, errorCb));
	}

	private List<string> replayKeyCache;
}
