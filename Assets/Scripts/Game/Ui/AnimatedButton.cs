using System;
using RiseAndSwine.Core;
using RiseAndSwine.Saves;
using RiseAndSwine.SpineBake;
using UnityEngine;

namespace RiseAndSwine.Ui
{
	public class AnimatedButton : Widget
	{
		public MethodCaller MethodToCall
		{
			get
			{
				return methodToCall;
			}
		}

		public EventSender EventSender
		{
			get
			{
				return eventToSend;
			}
		}

		public PressAction Action => m_action;

		private void Awake()
		{
			methodToCall.PrepareCall();
			if (m_action != null)
			{
				m_action.Prepare();
			}
			if (skeletonAnimation.State == null)
			{
				skeletonAnimation.Initialize(true);
			}
			skeletonAnimation.State.Event += OnAnimationEvent;
			if (requirements != null)
			{
				PlayerLevelRequirement playerLevelRequirement = requirements;
				playerLevelRequirement.OnUnlock += new Action<bool>(OnUnlockActions);
			}
		}

		private void OnAnimationEvent(SpineCompactAnimationState state, int trackIndex, SpineCompactEvent e)
		{
			if (OnOpenAnimationEvent != null)
			{
				OnOpenAnimationEvent(e);
			}
		}

		private void OnDestroy()
		{
			if (requirements != null)
			{
				PlayerLevelRequirement playerLevelRequirement = requirements;
				playerLevelRequirement.OnUnlock -= new Action<bool>(OnUnlockActions);
			}
		}

		private void Start()
		{
			SetIdle(false);
		}

		private void OnUnlockActions(bool unlocked)
		{
			if (unlocked)
			{
				UnlockSequence(false);
			}
			else
			{
				SetIdle(true);
			}
		}

		private void SetIdle(bool force = false)
		{
			if (idleSet && !force)
			{
				return;
			}
			locked = (requirements != null && requirements.IsLocked);
			string text = (!locked) ? unlockedIdle : lockedIdle;
			if (!string.IsNullOrEmpty(text))
			{
				skeletonAnimation.State.ClearTracks();
				skeletonAnimation.State.AddAnimation(0, text, true, 0f);
				idleSet = true;
			}
		}

		public void UnlockSequence(bool forcePlayUnlock = false)
		{
			string key = string.Format("UnlockShown_{0}", gameObject.name);
			if (!string.IsNullOrEmpty(unlock) && (forcePlayUnlock || !GameProgress.GetBool(key, false, GameProgress.Location.Local, null)))
			{
				skeletonAnimation.State.ClearTracks();
				skeletonAnimation.State.AddAnimation(0, unlock, false, 0f);
				GameProgress.SetBool(key, true, GameProgress.Location.Local);
				if (!string.IsNullOrEmpty(unlockedIdle))
				{
					skeletonAnimation.State.AddAnimation(0, unlockedIdle, true, 0f);
				}
				idleSet = true;
				locked = false;
			}
		}

		protected override void OnActivate()
		{
			if (locked)
			{
				if (!string.IsNullOrEmpty(touchLocked) || !string.IsNullOrEmpty(lockedIdle))
				{
					skeletonAnimation.State.ClearTracks();
				}
				if (!string.IsNullOrEmpty(touchLocked))
				{
					skeletonAnimation.State.AddAnimation(0, touchLocked, false, 0f);
				}
				if (!string.IsNullOrEmpty(lockedIdle))
				{
					skeletonAnimation.State.AddAnimation(0, lockedIdle, true, 0f);
				}
			}
			if (eventToSend.HasEvent())
			{
				eventToSend.Send();
			}
			// As in Button.OnActivate: a method set at run time wins over the
			// action of a migrated button.
			if (m_action != null && string.IsNullOrEmpty(methodToCall.MethodToInvoke))
			{
				m_action.Invoke();
			}
			else if (methodToCall.TargetComponent != null)
			{
				methodToCall.Call();
			}
		}

		protected override void OnInput(InputEvent input)
		{
			if (input.type == InputEvent.EventType.Press)
			{
				Activate();
			}
			else if (input.type == InputEvent.EventType.Release)
			{
				Release();
			}
		}

		public Action<SpineCompactEvent> OnOpenAnimationEvent;

		[SerializeField]
		private SpineCompactPlayback skeletonAnimation;

		[SerializeField]
		private string lockedIdle;

		[SerializeField]
		private string unlockedIdle;

		[SerializeField]
		private string touchLocked;

		[SerializeField]
		private string unlock;

		[SerializeField]
		private MethodCaller methodToCall;

		[SerializeField]
		private EventSender eventToSend;

		[SerializeField]
		private PressAction m_action;

		[SerializeField]
		private PlayerLevelRequirement requirements;

		private bool locked;

		private bool idleSet;
	}
}
