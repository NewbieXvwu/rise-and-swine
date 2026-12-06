using RiseAndSwine.Saves;
using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	public class CompactEpisodeTarget : Widget
	{
		protected override void OnActivate()
		{
			if (episodeSelector != null)
			{
				episodeSelector.MoveToTargetIndex(elementIndex, isSandboxSelection);
			}
		}

		public void SetAsLastTarget()
		{
			UserSettings.SetInt(CompactEpisodeSelector.CurrentSandboxEpisodeKey, elementIndex);
		}

		[SerializeField]
		private int elementIndex;

		[SerializeField]
		private bool isSandboxSelection;

		public CompactEpisodeSelector episodeSelector;
	}
}
