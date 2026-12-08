using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Audio
{
	/// <summary>Turns the sound on or off.</summary>
	public sealed class AudioButtonAction : PressAction
	{
		[SerializeField]
		private AudioButton m_target;

		public override Component Target => m_target;

		public override void Invoke()
		{
			m_target.ToggleAudio();
		}
	}
}
