using System.Collections.Generic;
using RiseAndSwine.Core;
using RiseAndSwine.Modding;
using RiseAndSwine.Parts;
using UnityEngine;

namespace RiseAndSwine.Construction
{
	/// <summary>Shows and removes the glue effect on glued parts.</summary>
	public class Glue : MonoBehaviour
	{
		public static void ShowSuperGlue(Contraption contraption, Type type)
		{
			if (type == Type.None)
			{
				return;
			}
			if (contraption.CurrentGlue != Type.None || contraption.CurrentGlue != type)
			{
				RemoveSuperGlue(contraption);
			}
			ShowSuperGlue(contraption, type, contraption.Parts);
		}

		public static void ShowSuperGlue(Contraption contraption, Type type, List<BasePart> parts)
		{
			foreach (BasePart basePart in parts)
			{
				if (IsPartTypeRequireGlue(basePart.Id))
				{
					BasePart anotherPart = contraption.FindPartAt(basePart.m_coordX - 1, basePart.m_coordY);
					BasePart anotherPart2 = contraption.FindPartAt(basePart.m_coordX + 1, basePart.m_coordY);
					BasePart anotherPart3 = contraption.FindPartAt(basePart.m_coordX, basePart.m_coordY - 1);
					BasePart anotherPart4 = contraption.FindPartAt(basePart.m_coordX, basePart.m_coordY + 1);
					Glue exists = basePart.GetComponent<Glue>();
					if (exists == null)
					{
						exists = basePart.gameObject.AddComponent<Glue>();
					}
					CheckSideAndAppendGlue(basePart, anotherPart, Direction.Left, type);
					CheckSideAndAppendGlue(basePart, anotherPart2, Direction.Right, type);
					CheckSideAndAppendGlue(basePart, anotherPart4, Direction.Up, type);
					CheckSideAndAppendGlue(basePart, anotherPart3, Direction.Down, type);
				}
			}
		}

		public static void RemoveSuperGlue(Contraption contraption)
		{
			RemoveSuperGlue(contraption.Parts);
		}

		public static void RemoveSuperGlue(List<BasePart> parts)
		{
			foreach (BasePart basePart in parts)
			{
				if (IsPartTypeRequireGlue(basePart.Id))
				{
					Glue component = basePart.GetComponent<Glue>();
					if (component != null)
					{
						for (int i = basePart.transform.childCount - 1; i >= 0; i--)
						{
							GameObject gameObject = basePart.transform.GetChild(i).gameObject;
							if (gameObject.name.StartsWith(WPFMonoBehaviour.gameData.m_glueSprite.name) || gameObject.name.StartsWith(WPFMonoBehaviour.gameData.m_alienGlueSprite.name))
							{
								DestroyImmediate(gameObject);
							}
						}
						DestroyImmediate(component);
					}
				}
			}
		}

		public static bool ContraptionHasGluedParts(Contraption contraption)
		{
			foreach (BasePart x in contraption.Parts)
			{
				if (x.GetComponent<Glue>() != null)
				{
					return true;
				}
			}
			return false;
		}

		private static bool IsPartTypeRequireGlue(ResourceId id)
		{
			return id == PartIds.WoodenFrame || id == PartIds.MetalFrame;
		}

		private static void AddSuperGlueSprite(Glue glue, Direction dir, Type type)
		{
			GameObject gameObject = (type != Type.Alien ? WPFMonoBehaviour.gameData.m_glueSprite : WPFMonoBehaviour.gameData.m_alienGlueSprite);
			Vector3 localPosition = new Vector3(((dir != Direction.Left) ? ((dir != Direction.Right) ? 0f : 0.5f) : (-0.5f)), ((dir != Direction.Down) ? ((dir != Direction.Up) ? 0f : 0.5f) : (-0.5f)), -0.01f);
			Quaternion localRotation = Quaternion.AngleAxis((dir != Direction.Up && dir != Direction.Down) ? 0f : 90f, Vector3.back);
			Transform transform = Instantiate<GameObject>(gameObject).transform;
			transform.parent = glue.transform;
			transform.localPosition = localPosition;
			transform.localRotation = localRotation;
			glue.m_GlueDirectionMask |= (int)dir;
		}

		private static void CheckSideAndAppendGlue(BasePart partWithGlue, BasePart anotherPart, Direction dir, Type type)
		{
			bool isVerticalSide = dir == Direction.Up || dir == Direction.Down;
			bool isHorizontalSide = dir == Direction.Left || dir == Direction.Right;
			Glue component = partWithGlue.GetComponent<Glue>();
			if (anotherPart != null)
			{
				Glue anotherGlue = anotherPart.GetComponent<Glue>();
				BasePart.JointConnectionDirection jointConnectionDirection = anotherPart.GetJointConnectionDirection();
				bool hasCardinalDirection = BasePart.IsDirection(jointConnectionDirection);
				bool connectsOnSameSide = (hasCardinalDirection && OppositeGlueDir(BasePart.ConvertDirection(jointConnectionDirection)) == dir) || (isVerticalSide && jointConnectionDirection == BasePart.JointConnectionDirection.UpAndDown) || (isHorizontalSide && jointConnectionDirection == BasePart.JointConnectionDirection.LeftAndRight) || (jointConnectionDirection == BasePart.JointConnectionDirection.Any && anotherPart.GetJointConnectionType() != BasePart.JointConnectionType.None);
				if ((component.m_GlueDirectionMask & (int)dir) == 0)
				{
					if (anotherGlue)
					{
						if ((anotherGlue.m_GlueDirectionMask & (int)OppositeGlueDir(dir)) == 0)
						{
							AddSuperGlueSprite(component, dir, type);
						}
					}
					else if (IsPartTypeRequireGlue(anotherPart.Id) || connectsOnSameSide)
					{
						AddSuperGlueSprite(component, dir, type);
					}
					else
					{
						RemoveSuperGlueSprite(component, dir);
					}
				}
				else if (!IsPartTypeRequireGlue(anotherPart.Id) && !connectsOnSameSide)
				{
					RemoveSuperGlueSprite(component, dir);
				}
			}
			else if (!anotherPart && (component.m_GlueDirectionMask & (int)dir) != 0)
			{
				RemoveSuperGlueSprite(component, dir);
			}
		}

		private static void RemoveSuperGlueSprite(Glue glue, Direction dir)
		{
			if (glue != null && (glue.m_GlueDirectionMask & (int)dir) != 0)
			{
				for (int i = glue.transform.childCount - 1; i >= 0; i--)
				{
					GameObject gameObject = glue.transform.GetChild(i).gameObject;
					if (gameObject.name.StartsWith(WPFMonoBehaviour.gameData.m_glueSprite.name) || gameObject.name.StartsWith(WPFMonoBehaviour.gameData.m_alienGlueSprite.name))
					{
						switch (dir)
						{
							case Direction.Left:
								if (gameObject.transform.localPosition.x < 0f)
								{
									DestroyImmediate(gameObject);
								}
								break;
							case Direction.Right:
								if (gameObject.transform.localPosition.x > 0f)
								{
									DestroyImmediate(gameObject);
								}
								break;
							case Direction.Up:
								if (gameObject.transform.localPosition.y > 0f)
								{
									DestroyImmediate(gameObject);
								}
								break;
							case Direction.Down:
								if (gameObject.transform.localPosition.y < 0f)
								{
									DestroyImmediate(gameObject);
								}
								break;
						}
					}
				}
				glue.m_GlueDirectionMask &= (int)(~(int)dir);
			}
		}

		public static Direction OppositeGlueDir(Direction dir)
		{
			if (dir == Direction.Left || dir == Direction.Right)
			{
				return (dir != Direction.Left) ? Direction.Left : Direction.Right;
			}
			return (dir != Direction.Up) ? Direction.Up : Direction.Down;
		}

		public static Direction OppositeGlueDir(BasePart.Direction dir)
		{
			if (dir == BasePart.Direction.Left || dir == BasePart.Direction.Right)
			{
				return (dir != BasePart.Direction.Left) ? Direction.Left : Direction.Right;
			}
			return (dir != BasePart.Direction.Up) ? Direction.Up : Direction.Down;
		}

		public int m_GlueDirectionMask;

		/// <summary>The sides of a part that glue joins, as bits of a mask.</summary>
		public enum Direction
		{
			Left = 1,
			Right,
			Up = 4,
			Down = 8
		}

		/// <summary>The kinds of glue.</summary>
		public enum Type
		{
			None,
			Regular,
			Alien
		}
	}
}
