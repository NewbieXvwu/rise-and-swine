using UnityEngine;

namespace RiseAndSwine.Ui
{
	/// <summary>
	/// The component a button calls when it is pressed, on the button's own
	/// GameObject. Each subclass calls the methods of one target component
	/// type through a typed reference (m_target). A subclass that can call more
	/// than one method stores which one as its nested Kind enum; prefabs store
	/// that as a number, so new members are appended and never reordered
	/// (tools/namecheck/expected/press-actions.txt).
	///
	/// An action has no Awake, Start or Update and calls no UnityEngine.Random,
	/// so adding one to a button changes nothing until the button is pressed.
	/// </summary>
	public abstract class PressAction : MonoBehaviour, IPressAction
	{
		// The component the action calls.
		public abstract Component Target { get; }

		// Called from the button's Awake, where it prepared its MethodCaller
		// before the actions. An action always has a target, so a missing one is broken
		// data: say so now rather than throw when the button is pressed.
		public virtual void Prepare()
		{
			if (Target == null)
			{
				Debug.LogError(GetType().Name + " on " + name + " has no target", this);
			}
		}

		public abstract void Invoke();

		// What MethodCaller.SetMethod did when code gave it no target: it
		// threw before it changed anything. An action's Set does the same, so
		// the button keeps what it had (Button.ActionOf).
		protected static void RequireTarget(Component target)
		{
			if (target == null)
			{
				throw new System.NullReferenceException("A press action was given no target.");
			}
		}
	}
}
