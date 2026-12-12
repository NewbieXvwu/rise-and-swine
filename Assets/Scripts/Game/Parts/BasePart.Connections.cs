using System;
using System.Collections;
using System.Collections.Generic;
using RiseAndSwine.Audio;
using RiseAndSwine.CakeRace;
using RiseAndSwine.Construction;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Modding;
using RiseAndSwine.Presentation;
using RiseAndSwine.Store;
using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Parts
{
	public partial class BasePart
	{
		public bool IsFlipped()
		{
			return m_flipped;
		}

		public void SetFlipped(bool flipped)
		{
			m_flipped = flipped;
			if (m_flipped)
			{
				transform.localRotation = Quaternion.AngleAxis(180f, Vector3.up);
			}
			else
			{
				transform.localRotation = Quaternion.identity;
			}
			OnFlipped();
		}

		public static BasePart.Direction ConvertDirection(BasePart.JointConnectionDirection direction)
		{
			return (BasePart.Direction)(direction - 1);
		}

		public static bool IsDirection(BasePart.JointConnectionDirection direction)
		{
			return direction == BasePart.JointConnectionDirection.Left || direction == BasePart.JointConnectionDirection.Right || direction == BasePart.JointConnectionDirection.Up || direction == BasePart.JointConnectionDirection.Down;
		}

		public BasePart.JointConnectionDirection GetJointConnectionDirection()
		{
			return GlobalJointConnectionDirection(m_jointConnectionDirection);
		}

		public BasePart.JointConnectionDirection GetCustomJointConnectionDirection()
		{
			return GlobalJointConnectionDirection(m_customJointConnectionDirection);
		}

		public JointConnectionDirection GlobalJointConnectionDirection(JointConnectionDirection localDirection)
		{
			if (localDirection == BasePart.JointConnectionDirection.Any || localDirection == BasePart.JointConnectionDirection.None)
			{
				return localDirection;
			}
			JointConnectionDirection jointConnectionDirection = localDirection;
			if (localDirection == BasePart.JointConnectionDirection.LeftAndRight)
			{
				if (m_gridRotation == BasePart.GridRotation.Deg_90 || m_gridRotation == BasePart.GridRotation.Deg_270)
				{
					jointConnectionDirection = BasePart.JointConnectionDirection.UpAndDown;
				}
			}
			else if (localDirection == BasePart.JointConnectionDirection.UpAndDown)
			{
				if (m_gridRotation == BasePart.GridRotation.Deg_90 || m_gridRotation == BasePart.GridRotation.Deg_270)
				{
					jointConnectionDirection = BasePart.JointConnectionDirection.LeftAndRight;
				}
			}
			else
			{
				const int cardinalDirectionCount = 4;
				jointConnectionDirection = (JointConnectionDirection)(((int)(localDirection - 1) + (int)m_gridRotation) % cardinalDirectionCount + 1);
			}
			if (m_flipped)
			{
				if (jointConnectionDirection == BasePart.JointConnectionDirection.Left)
				{
					return BasePart.JointConnectionDirection.Right;
				}
				if (jointConnectionDirection == BasePart.JointConnectionDirection.Right)
				{
					return BasePart.JointConnectionDirection.Left;
				}
			}
			return jointConnectionDirection;
		}

		public static BasePart.Direction InverseDirection(BasePart.Direction direction)
		{
			switch (direction)
			{
				case BasePart.Direction.Right:
					return BasePart.Direction.Left;
				case BasePart.Direction.Up:
					return BasePart.Direction.Down;
				case BasePart.Direction.Left:
					return BasePart.Direction.Right;
				case BasePart.Direction.Down:
					return BasePart.Direction.Up;
				default:
					return BasePart.Direction.Right;
			}
		}

		public bool CanConnectTo(BasePart.Direction direction)
		{
			switch (GetJointConnectionDirection())
			{
				case BasePart.JointConnectionDirection.Any:
					return true;
				case BasePart.JointConnectionDirection.Right:
					return direction == BasePart.Direction.Right;
				case BasePart.JointConnectionDirection.Up:
					return direction == BasePart.Direction.Up;
				case BasePart.JointConnectionDirection.Left:
					return direction == BasePart.Direction.Left;
				case BasePart.JointConnectionDirection.Down:
					return direction == BasePart.Direction.Down;
				case BasePart.JointConnectionDirection.LeftAndRight:
					return direction == BasePart.Direction.Left || direction == BasePart.Direction.Right;
				case BasePart.JointConnectionDirection.UpAndDown:
					return direction == BasePart.Direction.Up || direction == BasePart.Direction.Down;
				case BasePart.JointConnectionDirection.None:
					return false;
				default:
					return false;
			}
		}

		public bool CanCustomConnectTo(BasePart.Direction direction)
		{
			switch (GetCustomJointConnectionDirection())
			{
				case BasePart.JointConnectionDirection.Any:
					return true;
				case BasePart.JointConnectionDirection.Right:
					return direction == BasePart.Direction.Right;
				case BasePart.JointConnectionDirection.Up:
					return direction == BasePart.Direction.Up;
				case BasePart.JointConnectionDirection.Left:
					return direction == BasePart.Direction.Left;
				case BasePart.JointConnectionDirection.Down:
					return direction == BasePart.Direction.Down;
				case BasePart.JointConnectionDirection.LeftAndRight:
					return direction == BasePart.Direction.Left || direction == BasePart.Direction.Right;
				case BasePart.JointConnectionDirection.UpAndDown:
					return direction == BasePart.Direction.Up || direction == BasePart.Direction.Down;
				case BasePart.JointConnectionDirection.None:
					return false;
				default:
					return false;
			}
		}

		public static Direction Rotate(Direction direction, GridRotation rotation)
		{
			const int cardinalDirectionCount = 4;
			return (Direction)(((int)direction + (int)rotation) % cardinalDirectionCount);
		}

		public static Direction RotateWithEightDirections(Direction direction, GridRotation rotation)
		{
			const int directionCountWithDiagonals = 8;
			return (Direction)(((int)direction + (int)rotation) % directionCountWithDiagonals);
		}

		public static GridRotation RotationTo(JointConnectionDirection source, JointConnectionDirection target)
		{
			if (source == BasePart.JointConnectionDirection.Any || target == BasePart.JointConnectionDirection.Any || source == BasePart.JointConnectionDirection.None || target == BasePart.JointConnectionDirection.None)
			{
				return BasePart.GridRotation.Deg_0;
			}
			if (source == BasePart.JointConnectionDirection.LeftAndRight)
			{
				if (target == BasePart.JointConnectionDirection.UpAndDown || target == BasePart.JointConnectionDirection.Up || target == BasePart.JointConnectionDirection.Down)
				{
					return BasePart.GridRotation.Deg_90;
				}
				return BasePart.GridRotation.Deg_0;
			}
			else
			{
				if (source != BasePart.JointConnectionDirection.UpAndDown)
				{
					const int cardinalDirectionCount = 4;
					int num = target - source;
					return (GridRotation)((num + cardinalDirectionCount) % cardinalDirectionCount);
				}
				if (target == BasePart.JointConnectionDirection.LeftAndRight || target == BasePart.JointConnectionDirection.Left || target == BasePart.JointConnectionDirection.Right)
				{
					return BasePart.GridRotation.Deg_90;
				}
				return BasePart.GridRotation.Deg_0;
			}
		}

		public float GetRotationAngle(BasePart.GridRotation rotation)
		{
			switch (rotation)
			{
				case BasePart.GridRotation.Deg_0:
					return 0f;
				case BasePart.GridRotation.Deg_90:
					return 90f;
				case BasePart.GridRotation.Deg_180:
					return 180f;
				case BasePart.GridRotation.Deg_270:
					return 270f;
				case BasePart.GridRotation.Deg_45:
					return 45f;
				case BasePart.GridRotation.Deg_135:
					return 135f;
				case BasePart.GridRotation.Deg_225:
					return 225f;
				case BasePart.GridRotation.Deg_315:
					return 315f;
				default:
					return 0f;
			}
		}

		public void RotateClockwise()
		{
			switch (m_gridRotation)
			{
				case BasePart.GridRotation.Deg_0:
					if (!m_eightWay)
					{
						SetRotation(BasePart.GridRotation.Deg_270);
					}
					else
					{
						SetRotation(BasePart.GridRotation.Deg_315);
					}
					break;
				case BasePart.GridRotation.Deg_90:
					if (!m_eightWay)
					{
						SetRotation(BasePart.GridRotation.Deg_0);
					}
					else
					{
						SetRotation(BasePart.GridRotation.Deg_45);
					}
					break;
				case BasePart.GridRotation.Deg_180:
					if (!m_eightWay)
					{
						SetRotation(BasePart.GridRotation.Deg_90);
					}
					else
					{
						SetRotation(BasePart.GridRotation.Deg_135);
					}
					break;
				case BasePart.GridRotation.Deg_270:
					if (!m_eightWay)
					{
						SetRotation(BasePart.GridRotation.Deg_180);
					}
					else
					{
						SetRotation(BasePart.GridRotation.Deg_225);
					}
					break;
				case BasePart.GridRotation.Deg_45:
					SetRotation(BasePart.GridRotation.Deg_0);
					break;
				case BasePart.GridRotation.Deg_135:
					SetRotation(BasePart.GridRotation.Deg_90);
					break;
				case BasePart.GridRotation.Deg_225:
					SetRotation(BasePart.GridRotation.Deg_180);
					break;
				case BasePart.GridRotation.Deg_315:
					SetRotation(BasePart.GridRotation.Deg_270);
					break;
			}
		}

		public static Vector3 GetDirectionVector(BasePart.Direction direction)
		{
			switch (direction)
			{
				case BasePart.Direction.Right:
					return Vector3.right;
				case BasePart.Direction.Up:
					return Vector3.up;
				case BasePart.Direction.Left:
					return -Vector3.right;
				case BasePart.Direction.Down:
					return -Vector3.up;
				default:
					return Vector3.up;
			}
		}
	}
}
