using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	/// <summary>
	/// Loads a sandbox level, opens the special sandbox's purchase or goes
	/// back to the episodes. The sandbox level selection scene stores the
	/// back button's; the sandbox level buttons (SandboxLevelButton,
	/// SandboxLevelSpecialButton, SandboxSkullLevelButton) give theirs one
	/// at run time (Set), where they called MethodCaller.SetMethod before.
	/// </summary>
	public sealed class SandboxSelectorAction : PressAction
	{
		/// <summary>Which method the button calls. Stored as a number in scenes: append new members, never reorder.</summary>
		public enum Kind
		{
			None = 0,
			GoToEpisodeSelection = 1,
			LoadSandboxLevel = 2,
			OpenIapPopup = 3,
		}

		[SerializeField]
		private SandboxSelector m_target;

		[SerializeField]
		private Kind m_kind;

		// The sandbox LoadSandboxLevel loads, by its identifier.
		[SerializeField]
		private string m_identifier;

		public override Component Target => m_target;

		public override void Invoke()
		{
			switch (m_kind)
			{
				case Kind.GoToEpisodeSelection:
					m_target.GoToEpisodeSelection();
					break;
				case Kind.LoadSandboxLevel:
					m_target.LoadSandboxLevel(m_identifier);
					break;
				case Kind.OpenIapPopup:
					m_target.OpenIapPopup();
					break;
				default:
					Debug.LogError(nameof(SandboxSelectorAction) + " on " + name + " has no kind", this);
					break;
			}
		}

		/// <summary>
		/// What MethodCaller.SetMethod(target, method) did: sets the target
		/// and the method and keeps the argument.
		/// </summary>
		public SandboxSelectorAction Set(SandboxSelector target, Kind kind)
		{
			RequireTarget(target);
			m_target = target;
			m_kind = kind;
			return this;
		}

		/// <summary>
		/// What MethodCaller.SetMethod(target, method, identifier) did: sets
		/// the target, the method and the argument.
		/// </summary>
		public SandboxSelectorAction Set(SandboxSelector target, Kind kind, string identifier)
		{
			Set(target, kind);
			m_identifier = identifier;
			return this;
		}
	}
}
