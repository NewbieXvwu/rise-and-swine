using System;
using Spine.Unity;
using UnityEngine;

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

	private void Awake()
	{
		methodToCall.PrepareCall();
		if (skeletonAnimation.state == null)
		{
			skeletonAnimation.Initialize(true);
		}
		skeletonAnimation.state.Event += OnAnimationEvent;
		if (requirements != null)
		{
			PlayerLevelRequirement playerLevelRequirement = requirements;
			playerLevelRequirement.OnUnlock = (Action<bool>)Delegate.Combine(playerLevelRequirement.OnUnlock, new Action<bool>(OnUnlockActions));
		}
	}

	private void OnAnimationEvent(Spine.AnimationState state, int trackIndex, Spine.Event e)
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
			playerLevelRequirement.OnUnlock = (Action<bool>)Delegate.Remove(playerLevelRequirement.OnUnlock, new Action<bool>(OnUnlockActions));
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
			skeletonAnimation.state.ClearTracks();
			skeletonAnimation.state.AddAnimation(0, text, true, 0f);
			idleSet = true;
		}
	}

	public void UnlockSequence(bool forcePlayUnlock = false)
	{
		string key = string.Format("UnlockShown_{0}", base.gameObject.name);
		if (!string.IsNullOrEmpty(unlock) && (forcePlayUnlock || !GameProgress.GetBool(key, false, GameProgress.Location.Local, null)))
		{
			skeletonAnimation.state.ClearTracks();
			skeletonAnimation.state.AddAnimation(0, unlock, false, 0f);
			GameProgress.SetBool(key, true, GameProgress.Location.Local);
			if (!string.IsNullOrEmpty(unlockedIdle))
			{
				skeletonAnimation.state.AddAnimation(0, unlockedIdle, true, 0f);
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
				skeletonAnimation.state.ClearTracks();
			}
			if (!string.IsNullOrEmpty(touchLocked))
			{
				skeletonAnimation.state.AddAnimation(0, touchLocked, false, 0f);
			}
			if (!string.IsNullOrEmpty(lockedIdle))
			{
				skeletonAnimation.state.AddAnimation(0, lockedIdle, true, 0f);
			}
		}
		if (eventToSend.HasEvent())
		{
			eventToSend.Send();
		}
		if (methodToCall.TargetComponent != null)
		{
			methodToCall.Call();
		}
	}

	protected override void OnInput(InputEvent input)
	{
		if (input.type == InputEvent.EventType.Press)
		{
			base.Activate();
		}
		else if (input.type == InputEvent.EventType.Release)
		{
			base.Release();
		}
	}

	public Action<Spine.Event> OnOpenAnimationEvent;

	[SerializeField]
	private SkeletonAnimation skeletonAnimation;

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
	private PlayerLevelRequirement requirements;

	private bool locked;

	private bool idleSet;
}
