using System;
using System.Collections.Generic;
using UnityEngine;

namespace RiseAndSwine.CakeRace
{
	/// <summary>The cake race tracks, found by level and track index or by identifier.</summary>
	[Serializable]
	public class CakeRaceData : ScriptableObject
	{
		public bool GetInfo(int episodeIndex, int levelIndex, int trackIndex, out CakeRaceInfo? info)
		{
			info = null;
			for (int i = 0; i < data.Count; i++)
			{
				if (data[i].EpisodeIndex == episodeIndex && data[i].LevelIndex == levelIndex && data[i].TrackIndex == trackIndex && data[i].RegularLevel)
				{
					info = new CakeRaceInfo?(data[i]);
					return true;
				}
			}
			return false;
		}

		public bool GetInfo(string identifier, int trackIndex, out CakeRaceInfo? info)
		{
			info = null;
			if (string.IsNullOrEmpty(identifier))
			{
				return false;
			}
			for (int i = 0; i < data.Count; i++)
			{
				if (data[i].Identifier == identifier && data[i].TrackIndex == trackIndex && data[i].SpecialLevel)
				{
					info = new CakeRaceInfo?(data[i]);
					return true;
				}
			}
			return false;
		}

		public bool GetInfo(string uniqueIdentifier, out CakeRaceInfo? info)
		{
			info = null;
			if (string.IsNullOrEmpty(uniqueIdentifier) || !uniqueIdentifier.Contains("_") || !uniqueIdentifier.Contains("-"))
			{
				return false;
			}
			string[] identifierParts = uniqueIdentifier.Split(new char[]
			{
				'_'
			});
			string levelIdentifier = identifierParts[0];
			string[] levelParts = levelIdentifier.Split(new char[]
			{
				'-'
			});
			int episodeIndex = -1;
			int levelIndex = -1;
			int trackIndex = -1;
			if (levelParts.Length >= 2 && int.TryParse(levelParts[0], out episodeIndex) && int.TryParse(levelParts[1], out levelIndex))
			{
				levelIdentifier = string.Empty;
			}
			if (identifierParts.Length >= 2 && !int.TryParse(identifierParts[1], out trackIndex))
			{
				return false;
			}
			if (!string.IsNullOrEmpty(levelIdentifier))
			{
				return GetInfo(levelIdentifier, trackIndex, out info);
			}
			return episodeIndex >= 0 && levelIndex >= 0 && GetInfo(episodeIndex, levelIndex, trackIndex, out info);
		}

		public int GetTrackCount(int episodeIndex, int levelIndex)
		{
			int trackCount = 0;
			for (int i = 0; i < data.Count; i++)
			{
				if (data[i].EpisodeIndex == episodeIndex && data[i].LevelIndex == levelIndex && data[i].RegularLevel)
				{
					trackCount++;
				}
			}
			return trackCount;
		}

		public int GetTrackCount(string identifier)
		{
			int trackCount = 0;
			if (string.IsNullOrEmpty(identifier))
			{
				return trackCount;
			}
			for (int i = 0; i < data.Count; i++)
			{
				if (data[i].Identifier == identifier && data[i].SpecialLevel)
				{
					trackCount++;
				}
			}
			return trackCount;
		}

		[SerializeField]
		private List<CakeRaceInfo> data;
	}
}
