using RiseAndSwine.Core;
using RiseAndSwine.Modding;
using UnityEngine;

namespace RiseAndSwine.Levels
{
	/// <summary>
	/// The ambient loop a level plays (<see cref="LevelDefinition.Ambient" />,
	/// phase H5 step 2b).
	/// </summary>
	/// <remarks>
	/// The original game chose the loop in <c>LevelManager.OnDataLoaded</c> by
	/// probing the loaded level with <c>GameObject.Find</c> for the names of
	/// eight background objects, with the dark level flag between them. That
	/// rule's result is now each level definition's data, migrated once by the
	/// Editor's <c>LevelAmbientData</c>. That tool and its test were deleted with
	/// the binary level data (I3 step (d)); the values are pinned in namecheck's
	/// <c>expected/level-definitions.txt</c>.
	/// </remarks>
	public static class LevelAmbients
	{
		/// <summary>
		/// The ambient loop of the registered level <paramref name="levelId" />:
		/// the prefab whose <see cref="AudioSource" /> loops, or null for a level
		/// with none. A level that is not registered logs an error and plays
		/// none.
		/// </summary>
		public static GameObject LoopOf(ResourceId levelId)
		{
			Registry<LevelDefinition> levels = LevelRegistry.Levels;
			if (levels == null)
			{
				// LevelRegistry.Levels has logged it.
				return null;
			}
			if (!levels.TryGet(levelId, out LevelDefinition level))
			{
				Debug.LogError($"{nameof(LevelAmbients)}: the level '{levelId}' is not registered, so it plays no ambient sound.");
				return null;
			}
			return LoopOf(level.Ambient);
		}

		/// <summary>
		/// The prefab of <paramref name="ambient" />'s loop, or null for
		/// <see cref="LevelAmbient.None" />. A value that names no loop logs an
		/// error and has none.
		/// </summary>
		public static GameObject LoopOf(LevelAmbient ambient)
		{
			// Each property loads its loop from its bundle; only the level's own
			// is read, as the original rule read only the loop it chose.
			switch (ambient)
			{
				case LevelAmbient.None:
					return null;
				case LevelAmbient.Jungle:
					return WPFMonoBehaviour.gameData.commonAudioCollection.AmbientJungle;
				case LevelAmbient.Plateau:
					return WPFMonoBehaviour.gameData.commonAudioCollection.AmbientPlateau;
				case LevelAmbient.Cave:
					return WPFMonoBehaviour.gameData.commonAudioCollection.AmbientCave;
				case LevelAmbient.Night:
					return WPFMonoBehaviour.gameData.commonAudioCollection.AmbientNight;
				case LevelAmbient.Morning:
					return WPFMonoBehaviour.gameData.commonAudioCollection.AmbientMorning;
				case LevelAmbient.Halloween:
					return WPFMonoBehaviour.gameData.commonAudioCollection.AmbientHalloween;
				case LevelAmbient.Maya:
					return WPFMonoBehaviour.gameData.commonAudioCollection.AmbientMaya;
				default:
					Debug.LogError($"{nameof(LevelAmbients)}: {(int)ambient} is not a {nameof(LevelAmbient)}, so the level plays no ambient sound.");
					return null;
			}
		}
	}
}
