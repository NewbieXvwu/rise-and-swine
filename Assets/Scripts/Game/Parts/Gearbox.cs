using System;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.Parts
{
	/// <summary>The gearbox: a touch switches it, and while it is on, the motor wheels and sticky wheels in its connected group spin backwards. It only counts as placed correctly inside a frame.</summary>
	public class Gearbox : BasePart
	{
		public override void Awake()
		{
			base.Awake();
			activeSprite.SetActive(activated);
			inactiveSprite.SetActive(!activated);
		}

		public override bool CanBeEnabled()
		{
			return true;
		}

		public override bool HasOnOffToggle()
		{
			return true;
		}

		public override bool IsEnabled()
		{
			return activated;
		}

		public override bool IsIntegralPart()
		{
			return true;
		}

		public override bool CanBeEnclosed()
		{
			return true;
		}

		public override bool ValidatePart()
		{
			return m_enclosedInto != null;
		}

		public override void OnDetach()
		{
			base.OnDetach();
		}

		protected override void OnTouch()
		{
			Singleton<AudioManager>.Instance.SpawnOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.gearboxSwitch, transform.position);
			activated = !activated;
			activeSprite.SetActive(activated);
			inactiveSprite.SetActive(!activated);
		}

		public GameObject activeSprite;

		public GameObject inactiveSprite;

		private bool activated;
	}
}
