using UnityEngine;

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
			if (borderMesh == null && border != null)
			{
				borderMesh = border.GetComponent<MeshFilter>().mesh;
			}
			if (mesh.vertices.Length != vertexCount * 2 || radius != lastRadius || angle != lastAngle || cutHeight != lastCutHeight)
			{
				if (vertexCount % 2 == 0)
				{
					vertexCount++;
				}
				mesh.Clear();
				newVertices = new Vector3[vertexCount * 2];
				newTriangles = new int[(vertexCount - 1) * 6];
				int farVertexIndex = vertexCount;
				int nearVertexIndex = 0;
				for (int i = 0; i < newTriangles.Length / 2; i += 3)
				{
					if (nearVertexIndex < vertexCount / 2)
					{
						newTriangles[i] = nearVertexIndex;
						newTriangles[i + 1] = farVertexIndex;
						newTriangles[i + 2] = nearVertexIndex + 1;
					}
					else
					{
						newTriangles[i] = nearVertexIndex;
						newTriangles[i + 1] = farVertexIndex + 1;
						newTriangles[i + 2] = nearVertexIndex + 1;
					}
					nearVertexIndex++;
					farVertexIndex++;
				}
				farVertexIndex = vertexCount;
				nearVertexIndex = 0;
				for (int j = newTriangles.Length / 2; j < newTriangles.Length; j += 3)
				{
					if (nearVertexIndex < vertexCount / 2)
					{
						newTriangles[j] = farVertexIndex;
						newTriangles[j + 1] = farVertexIndex + 1;
						newTriangles[j + 2] = nearVertexIndex + 1;
					}
					else
					{
						newTriangles[j] = farVertexIndex;
						newTriangles[j + 1] = farVertexIndex + 1;
						newTriangles[j + 2] = nearVertexIndex;
					}
					nearVertexIndex++;
					farVertexIndex++;
				}
				float angleRadians = angle * 0.0174532924f;
				float rightEdgeAngle = 1.57079637f - angleRadians / 2f;
				float leftEdgeAngle = 1.57079637f + angleRadians / 2f;
				float cutDistance = cutHeight / RiseAndSwine.Core.FloatMath.Cos(angleRadians / 2f);
				Vector3 leftEdgePoint = new Vector3(radius * RiseAndSwine.Core.FloatMath.Cos(leftEdgeAngle), radius * RiseAndSwine.Core.FloatMath.Sin(leftEdgeAngle));
				Vector3 rightEdgePoint = new Vector3(radius * RiseAndSwine.Core.FloatMath.Cos(rightEdgeAngle), radius * RiseAndSwine.Core.FloatMath.Sin(rightEdgeAngle));
				Vector3 leftCutPoint = leftEdgePoint.normalized * cutDistance;
				Vector3 rightCutPoint = rightEdgePoint.normalized * cutDistance;
				Vector3 cutSpan = rightCutPoint - leftCutPoint;
				float cutWidth = Vector3.Distance(rightCutPoint, leftCutPoint);
				float cutStep = cutWidth / (float)(vertexCount - 1);
				int vertexIndex = 0;
				newVertices[newVertices.Length / 2 - 1] = rightCutPoint;
				for (int k = 0; k < newVertices.Length / 2 - 1; k++)
				{
					newVertices[k] = leftCutPoint + cutSpan.normalized * (float)vertexIndex * cutStep;
					vertexIndex++;
				}
				float[] arcAngles = new float[vertexCount];
				float halfAngle = angleRadians / 2f;
				arcAngles[0] = -halfAngle;
				arcAngles[arcAngles.Length - 1] = 3.14159274f + halfAngle;
				float angleStep = (3.14159274f + 2f * halfAngle) / (float)(vertexCount - 1);
				for (int l = 1; l < arcAngles.Length - 1; l++)
				{
					arcAngles[l] = arcAngles[0] + (float)l * angleStep;
				}
				float centerHalfAngle = angleRadians / 2f;
				float centerAngle = 1.57079637f - centerHalfAngle;
				Vector3 edgeMidpoint = new Vector3((leftEdgePoint.x + rightEdgePoint.x) / 2f, (leftEdgePoint.y + rightEdgePoint.y) / 2f);
				float halfEdgeDistance = (rightEdgePoint - edgeMidpoint).magnitude;
				float arcCenterOffset = halfEdgeDistance / RiseAndSwine.Core.FloatMath.Tan(centerAngle);
				arcCenter = new Vector3(edgeMidpoint.x, edgeMidpoint.y + arcCenterOffset);
				float arcRadius = arcCenterOffset / RiseAndSwine.Core.FloatMath.Cos(centerAngle);
				vertexIndex = arcAngles.Length - 1;
				for (int m = vertexCount; m < newVertices.Length; m++)
				{
					float arcX = arcCenter.x + arcRadius * RiseAndSwine.Core.FloatMath.Cos(arcAngles[vertexIndex]);
					float arcY = arcCenter.y + arcRadius * RiseAndSwine.Core.FloatMath.Sin(arcAngles[vertexIndex]);
					newVertices[m] = new Vector3(arcX, arcY);
					vertexIndex--;
				}
				newUV = new Vector2[newVertices.Length];
				for (int n = 0; n < newUV.Length; n++)
				{
					newUV[n] = new Vector2(newVertices[n].x, newVertices[n].y);
				}
				if (border != null)
				{
					leftCutPoint = new Vector3(leftCutPoint.x - borderWidth * RiseAndSwine.Core.FloatMath.Sin(0.7853982f), leftCutPoint.y - borderWidth * RiseAndSwine.Core.FloatMath.Cos(0.7853982f));
					rightCutPoint = new Vector3(rightCutPoint.x + borderWidth * RiseAndSwine.Core.FloatMath.Sin(0.7853982f), rightCutPoint.y - borderWidth * RiseAndSwine.Core.FloatMath.Cos(0.7853982f));
					cutSpan = rightCutPoint - leftCutPoint;
					cutWidth = Vector3.Distance(rightCutPoint, leftCutPoint);
					cutStep = cutWidth / (float)(vertexCount - 1);
					vertexIndex = 0;
					Vector3[] borderMeshVertices = new Vector3[newVertices.Length];
					borderMeshVertices[borderMeshVertices.Length / 2 - 1] = rightCutPoint;
					for (int cutVertexIndex = 0; cutVertexIndex < borderMeshVertices.Length / 2 - 1; cutVertexIndex++)
					{
						borderMeshVertices[cutVertexIndex] = leftCutPoint + cutSpan.normalized * (float)vertexIndex * cutStep;
						vertexIndex++;
					}
					arcAngles = new float[vertexCount];
					halfAngle = angleRadians / 2f;
					arcAngles[0] = -halfAngle;
					arcAngles[arcAngles.Length - 1] = 3.14159274f + halfAngle;
					angleStep = (3.14159274f + 2f * halfAngle) / (float)(vertexCount - 1);
					for (int angleIndex = 1; angleIndex < arcAngles.Length - 1; angleIndex++)
					{
						arcAngles[angleIndex] = arcAngles[0] + (float)angleIndex * angleStep;
					}
					arcRadius += borderWidth;
					colliderSize = arcRadius;
					vertexIndex = arcAngles.Length - 1;
					for (int borderVertexIndex = vertexCount; borderVertexIndex < borderMeshVertices.Length; borderVertexIndex++)
					{
						float borderX = arcCenter.x + arcRadius * RiseAndSwine.Core.FloatMath.Cos(arcAngles[vertexIndex]);
						float borderY = arcCenter.y + arcRadius * RiseAndSwine.Core.FloatMath.Sin(arcAngles[vertexIndex]);
						borderMeshVertices[borderVertexIndex] = new Vector3(borderX, borderY);
						vertexIndex--;
					}
					borderMesh.vertices = borderMeshVertices;
					borderMesh.uv = newUV;
					borderMesh.triangles = newTriangles;
					borderMesh.RecalculateNormals();
					borderMesh.RecalculateBounds();
				}
				mesh.vertices = newVertices;
				mesh.uv = newUV;
				mesh.triangles = newTriangles;
				mesh.RecalculateNormals();
				mesh.RecalculateBounds();
				lastRadius = radius;
				lastAngle = angle;
				lastCutHeight = cutHeight;
			}
		}

		public float angle = 90f;

		public float cutHeight = 1f;

		public Vector3 arcCenter;

		private float lastAngle;

		private float lastCutHeight;
	}
}
