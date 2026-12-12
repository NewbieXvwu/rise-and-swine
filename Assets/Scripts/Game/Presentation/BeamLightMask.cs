using UnityEngine;
using RiseAndSwine.Core;
using UnityEngine.Serialization;

namespace RiseAndSwine.Presentation
{
	public class BeamLightMask : PointLightMask
	{
		private void Update()
		{
			UpdateMesh();
		}

		public override void UpdateMesh()
		{
			if (m_borderMesh == null && m_border != null)
			{
				m_borderMesh = m_border.GetComponent<MeshFilter>().mesh;
			}
			if (m_mesh.vertices.Length != m_vertexCount * 2 || m_radius != m_lastRadius || m_angle != m_lastAngle || m_cutHeight != m_lastCutHeight)
			{
				if (m_vertexCount % 2 == 0)
				{
					m_vertexCount++;
				}
				m_mesh.Clear();
				m_vertices = new Vector3[m_vertexCount * 2];
				m_triangles = new int[(m_vertexCount - 1) * 6];
				int farVertexIndex = m_vertexCount;
				int nearVertexIndex = 0;
				for (int i = 0; i < m_triangles.Length / 2; i += 3)
				{
					if (nearVertexIndex < m_vertexCount / 2)
					{
						m_triangles[i] = nearVertexIndex;
						m_triangles[i + 1] = farVertexIndex;
						m_triangles[i + 2] = nearVertexIndex + 1;
					}
					else
					{
						m_triangles[i] = nearVertexIndex;
						m_triangles[i + 1] = farVertexIndex + 1;
						m_triangles[i + 2] = nearVertexIndex + 1;
					}
					nearVertexIndex++;
					farVertexIndex++;
				}
				farVertexIndex = m_vertexCount;
				nearVertexIndex = 0;
				for (int j = m_triangles.Length / 2; j < m_triangles.Length; j += 3)
				{
					if (nearVertexIndex < m_vertexCount / 2)
					{
						m_triangles[j] = farVertexIndex;
						m_triangles[j + 1] = farVertexIndex + 1;
						m_triangles[j + 2] = nearVertexIndex + 1;
					}
					else
					{
						m_triangles[j] = farVertexIndex;
						m_triangles[j + 1] = farVertexIndex + 1;
						m_triangles[j + 2] = nearVertexIndex;
					}
					nearVertexIndex++;
					farVertexIndex++;
				}
				float angleRadians = m_angle * 0.0174532924f;
				float rightEdgeAngle = 1.57079637f - angleRadians / 2f;
				float leftEdgeAngle = 1.57079637f + angleRadians / 2f;
				float cutDistance = m_cutHeight / FloatMath.Cos(angleRadians / 2f);
				Vector3 leftEdgePoint = new Vector3(m_radius * FloatMath.Cos(leftEdgeAngle), m_radius * FloatMath.Sin(leftEdgeAngle));
				Vector3 rightEdgePoint = new Vector3(m_radius * FloatMath.Cos(rightEdgeAngle), m_radius * FloatMath.Sin(rightEdgeAngle));
				Vector3 leftCutPoint = leftEdgePoint.normalized * cutDistance;
				Vector3 rightCutPoint = rightEdgePoint.normalized * cutDistance;
				Vector3 cutSpan = rightCutPoint - leftCutPoint;
				float cutWidth = Vector3.Distance(rightCutPoint, leftCutPoint);
				float cutStep = cutWidth / (float)(m_vertexCount - 1);
				int vertexIndex = 0;
				m_vertices[m_vertices.Length / 2 - 1] = rightCutPoint;
				for (int k = 0; k < m_vertices.Length / 2 - 1; k++)
				{
					m_vertices[k] = leftCutPoint + cutSpan.normalized * (float)vertexIndex * cutStep;
					vertexIndex++;
				}
				float[] arcAngles = new float[m_vertexCount];
				float halfAngle = angleRadians / 2f;
				arcAngles[0] = -halfAngle;
				arcAngles[arcAngles.Length - 1] = 3.14159274f + halfAngle;
				float angleStep = (3.14159274f + 2f * halfAngle) / (float)(m_vertexCount - 1);
				for (int l = 1; l < arcAngles.Length - 1; l++)
				{
					arcAngles[l] = arcAngles[0] + (float)l * angleStep;
				}
				float centerHalfAngle = angleRadians / 2f;
				float centerAngle = 1.57079637f - centerHalfAngle;
				Vector3 edgeMidpoint = new Vector3((leftEdgePoint.x + rightEdgePoint.x) / 2f, (leftEdgePoint.y + rightEdgePoint.y) / 2f);
				float halfEdgeDistance = (rightEdgePoint - edgeMidpoint).magnitude;
				float arcCenterOffset = halfEdgeDistance / FloatMath.Tan(centerAngle);
				m_arcCenter = new Vector3(edgeMidpoint.x, edgeMidpoint.y + arcCenterOffset);
				float arcRadius = arcCenterOffset / FloatMath.Cos(centerAngle);
				vertexIndex = arcAngles.Length - 1;
				for (int m = m_vertexCount; m < m_vertices.Length; m++)
				{
					float arcX = m_arcCenter.x + arcRadius * FloatMath.Cos(arcAngles[vertexIndex]);
					float arcY = m_arcCenter.y + arcRadius * FloatMath.Sin(arcAngles[vertexIndex]);
					m_vertices[m] = new Vector3(arcX, arcY);
					vertexIndex--;
				}
				m_uv = new Vector2[m_vertices.Length];
				for (int n = 0; n < m_uv.Length; n++)
				{
					m_uv[n] = new Vector2(m_vertices[n].x, m_vertices[n].y);
				}
				if (m_border != null)
				{
					leftCutPoint = new Vector3(leftCutPoint.x - m_borderWidth * FloatMath.Sin(0.7853982f), leftCutPoint.y - m_borderWidth * FloatMath.Cos(0.7853982f));
					rightCutPoint = new Vector3(rightCutPoint.x + m_borderWidth * FloatMath.Sin(0.7853982f), rightCutPoint.y - m_borderWidth * FloatMath.Cos(0.7853982f));
					cutSpan = rightCutPoint - leftCutPoint;
					cutWidth = Vector3.Distance(rightCutPoint, leftCutPoint);
					cutStep = cutWidth / (float)(m_vertexCount - 1);
					vertexIndex = 0;
					Vector3[] borderMeshVertices = new Vector3[m_vertices.Length];
					borderMeshVertices[borderMeshVertices.Length / 2 - 1] = rightCutPoint;
					for (int cutVertexIndex = 0; cutVertexIndex < borderMeshVertices.Length / 2 - 1; cutVertexIndex++)
					{
						borderMeshVertices[cutVertexIndex] = leftCutPoint + cutSpan.normalized * (float)vertexIndex * cutStep;
						vertexIndex++;
					}
					arcAngles = new float[m_vertexCount];
					halfAngle = angleRadians / 2f;
					arcAngles[0] = -halfAngle;
					arcAngles[arcAngles.Length - 1] = 3.14159274f + halfAngle;
					angleStep = (3.14159274f + 2f * halfAngle) / (float)(m_vertexCount - 1);
					for (int angleIndex = 1; angleIndex < arcAngles.Length - 1; angleIndex++)
					{
						arcAngles[angleIndex] = arcAngles[0] + (float)angleIndex * angleStep;
					}
					arcRadius += m_borderWidth;
					m_colliderSize = arcRadius;
					vertexIndex = arcAngles.Length - 1;
					for (int borderVertexIndex = m_vertexCount; borderVertexIndex < borderMeshVertices.Length; borderVertexIndex++)
					{
						float borderX = m_arcCenter.x + arcRadius * FloatMath.Cos(arcAngles[vertexIndex]);
						float borderY = m_arcCenter.y + arcRadius * FloatMath.Sin(arcAngles[vertexIndex]);
						borderMeshVertices[borderVertexIndex] = new Vector3(borderX, borderY);
						vertexIndex--;
					}
					m_borderMesh.vertices = borderMeshVertices;
					m_borderMesh.uv = m_uv;
					m_borderMesh.triangles = m_triangles;
					m_borderMesh.RecalculateNormals();
					m_borderMesh.RecalculateBounds();
				}
				m_mesh.vertices = m_vertices;
				m_mesh.uv = m_uv;
				m_mesh.triangles = m_triangles;
				m_mesh.RecalculateNormals();
				m_mesh.RecalculateBounds();
				m_lastRadius = m_radius;
				m_lastAngle = m_angle;
				m_lastCutHeight = m_cutHeight;
			}
		}

		public float Angle
		{
			get => m_angle;
			set => m_angle = value;
		}

		public float CutHeight
		{
			get => m_cutHeight;
			set => m_cutHeight = value;
		}

		public Vector3 ArcCenter => m_arcCenter;

		[FormerlySerializedAs("angle")]
		[SerializeField]
		private float m_angle = 90f;

		[FormerlySerializedAs("cutHeight")]
		[SerializeField]
		private float m_cutHeight = 1f;

		[FormerlySerializedAs("arcCenter")]
		[SerializeField]
		private Vector3 m_arcCenter;

		private float m_lastAngle;

		private float m_lastCutHeight;
	}
}
