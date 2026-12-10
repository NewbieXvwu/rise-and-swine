using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	/// <summary>Leaves an animated cutscene (Cutscene, not ComicPlayer): the first episode's opening.</summary>
	public sealed class CutsceneAction : PressAction
	{
		[SerializeField]
		private Cutscene m_target;

		public override Component Target => m_target;

		public override void Invoke()
		{
			m_target.Continue();
		}
	}
}
