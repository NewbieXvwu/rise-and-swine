using System;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.Levels
{
	/// <summary>A dessert the contraption collects in a level.</summary>
	public class Dessert : OneTimeCollectable
	{
		private void Awake()
		{
			if (prefabGlow && transform.childCount == 0)
			{
				GameObject gameObject = Instantiate<GameObject>(prefabGlow, transform.position + prefabGlow.transform.localPosition, prefabGlow.transform.localRotation * transform.rotation);
				gameObject.transform.parent = transform;
			}
		}

		public override void OnCollected()
		{
			base.OnCollected();
			EventManager.Send(new DessertCollectedEvent(this));
		}

		public override void Collect()
		{
			if (collected)
			{
				return;
			}
			if (collectedEffect)
			{
				Instantiate<ParticleSystem>(collectedEffect, transform.position, transform.rotation);
			}
			AudioManager instance = Singleton<AudioManager>.Instance;
			instance.Play2dEffect(WPFMonoBehaviour.gameData.commonAudioCollection.dessertCollected);
			collected = true;
			DisableGoal(true);
			EventManager.Send(default(ObjectiveAchieved));
			OnCollected();
		}

		protected override string GetNameKey()
		{
			return string.Empty;
		}

		public GameObject prefabGlow;

		public GameObject prefabIcon;

		public string saveId;

		[NonSerialized]
		public DessertPlace place;

		/// <summary>Sent when a dessert is collected.</summary>
		public struct DessertCollectedEvent : EventManager.Event
		{
			public DessertCollectedEvent(Dessert dessert)
			{
				this.dessert = dessert;
			}

			public Dessert dessert;
		}
	}
}
