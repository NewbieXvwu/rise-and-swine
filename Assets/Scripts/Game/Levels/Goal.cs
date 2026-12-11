using System.Collections.Generic;
using RiseAndSwine.Core;
using RiseAndSwine.Modding;
using RiseAndSwine.Parts;
using UnityEngine;

namespace RiseAndSwine.Levels
{
	public abstract class Goal : WPFMonoBehaviour
	{
		protected virtual void Start()
		{
			EventManager.Connect(this, new EventManager.OnEvent<GameStateChanged>(OnGameStateChanged));
		}

		protected virtual void OnDestroy()
		{
			EventManager.Disconnect(new EventManager.OnEvent<GameStateChanged>(OnGameStateChanged));
		}

		private void OnTriggerEnter(Collider col)
		{
			BasePart basePart = FindPart(col);
			if (basePart && (!(tag == "Goal") || !(col.transform.tag == "Sharp")))
			{
				WPFMonoBehaviour.levelManager.ContraptionRunning.FinishConnectedComponentSearch();
				CheckIfPartReachedGoal(basePart, col, PartIds.Pig);
				ResourceId extraTargetPartId = ExtraTargetPartId;
				if (extraTargetPartId != ResourceId.None)
				{
					CheckIfPartReachedGoal(basePart, col, extraTargetPartId);
				}
			}
		}

		protected bool CheckIfPartReachedGoal(BasePart part, Collider collider, ResourceId targetId)
		{
			BasePart basePart = WPFMonoBehaviour.levelManager.ContraptionRunning.FindPart(targetId);
			if (!basePart)
			{
				return false;
			}
			bool flag;
			if (targetId == PartIds.Pig)
			{
				flag = WPFMonoBehaviour.levelManager.ContraptionRunning.IsConnectedToPig(part, collider);
			}
			else
			{
				flag = WPFMonoBehaviour.levelManager.ContraptionRunning.IsConnectedTo(part, collider, basePart);
			}
			if (flag)
			{
				OnGoalEnter(basePart);
				return true;
			}
			List<BasePart> parts = WPFMonoBehaviour.levelManager.ContraptionRunning.Parts;
			for (int i = 0; i < parts.Count; i++)
			{
				BasePart basePart2 = parts[i];
				if (basePart2 && basePart2.ConnectedComponent == part.ConnectedComponent && Vector3.Distance(basePart2.Position, basePart.Position) < 2.5f)
				{
					OnGoalEnter(basePart);
					return true;
				}
			}
			return false;
		}

		protected BasePart FindPart(Collider collider)
		{
			Transform transform = collider.transform;
			while (transform != null)
			{
				BasePart component = transform.GetComponent<BasePart>();
				if (component)
				{
					return component;
				}
				transform = transform.parent;
			}
			return null;
		}

		private void OnGameStateChanged(GameStateChanged data)
		{
			if (data.state == LevelManager.GameState.Building)
			{
				OnReset();
			}
		}

		protected abstract void OnGoalEnter(BasePart part);

		protected abstract void OnReset();

		/// <summary>
		/// The part that also counts when it reaches the goal, or None:
		/// <see cref="m_extraTargetPart" />, the old integer, until I2-7 of the
		/// resource IDs note moves the field itself.
		/// </summary>
		public ResourceId ExtraTargetPartId => LegacyPartIds.ToId(m_extraTargetPart);

		public BasePart.PartType m_extraTargetPart;
	}
}
