using System;
using UnityEngine;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

/* 1. Need to figure out postive and negative vertices in the split
 *  - Need to create new vertices at the point of the slice
 * 2. Triangles formed by vertices need to be split apart
 *  - When vertices are split positively and negatively, need to reform triangles
 *  - Need to create new triangles at split locations
 * 3. Need to figure out normal data for lighting textures with split meshes
 * 4. Bones
 * 5. Materials
 */
public class MeshData
{
    public List<Vector3> Vertices;
    public List<Vector3> Normals;
    public List<List<int>> SubMeshes;

    public List<Color> Colors;
    public List<Color32> Colors32;
    
    public List<Vector2> UV; // stores textures, diffuse maps, specular maps
    public List<Vector2> UV2; // stores baked lightmaps
    public List<Vector2> UV3; // stores Real time lightmaps
    public List<Vector2> UV4; // extra mapping 
    
    public List<Vector4> Tangents;
    
    // Bone Data
    public List<BoneWeight> BoneWeights;

    public Matrix4x4 LtoW;
    public List<Vector3> VerticesWorldPos;
    public List<Matrix4x4> PointsLtoW;

    public Transform RootTransform;
    
    public List<int> posPoints, negPoints, posTriangles, negTriangles;
    
    public List<Material> Materials;

    // Bind Poses (https://discussions.unity.com/t/some-explanations-on-bindposes/442742)
    /* The Bind Pose Matrices allow a raw vertex of the mesh (in local coordinates) to be transformed into world-space
     * and then to each bone's local coordinate space, after which each bone's animation can be applied to the vertex in question
     * (under the influence of the weighting value). The mesh's bind pose takes the vertex from local space to world-space,
     * and then each bone's inverse bind pose takes the mesh vertex from world-space to the local space of that bone.
     * Once in the bone's local space, the bone's current animated transformation matrix is used to transform (deform)
     * the vertex's location. After all the bone influences have been taken into account, the vertex ends up in world-space
     * in its final deformed location. In other words, these bind pose matrices relate the location of a vertex in its local mesh space
     * to the same location of the vertex relative to each bones' local coordinate systems.
     * The mesh's Bind Pose Matrix takes its vertices into world-space, to the location at the time of binding,
     * and each bones' Bind Pose Matrix takes the bones from local space to world-space at the time of binding.
     *
     * Think of bind pose as the 'resting state' of bones relative to the mesh
     * Need to understand how vertices influence bones, so bindpose helps determine original positions of verticies relative to bones
     */
    public List<Matrix4x4> BindPoses;


    /// <summary>
    /// For every triangle split by plane, two new vertices are created as intersection points
    /// refers to the edge created between the two vertices made by the plane's cut
    /// Intersection Edges will store any pair of indices (an edge) where an intersection occurs between 
    /// </summary>
    public List<IndexVector> IntersectionEdges;

    public Dictionary<IndexVector, int> IntersectionEdgesDict = new Dictionary<IndexVector, int>();
    
    /// <summary>
    /// Need to create the boundary of new geometry
    /// Triangles will need to fill this sliced section
    /// </summary>
    public List<IndexVector> slicedSectionEdgeIndexes;
    
    /// <summary>
    /// Need to store information of rebuilt triangles after slicing.
    /// </summary>
    public List<List<SectionTriangle>> IntersectingPosTriangles, IntersectingNegTriangles;
    
    public bool NormalsExists { get { return Normals != null; } }
    public bool ColorsExists { get { return Colors != null; } }
    public bool Colors32Exists { get { return Colors32 != null; } }
    public bool UVExists { get { return UV != null; } }
    public bool UV2Exists { get { return UV2 != null; } }
    public bool UV3Exists { get { return UV3 != null; } }
    public bool UV4Exists { get { return UV4 != null; } }
    public bool TangentsExists { get { return Tangents != null; } }
    public bool BoneWeightsExists { get { return BoneWeights != null; } }
    public bool MaterialsExists { get { return Materials != null; } }    
    
   public MeshData(Mesh mesh, Transform newRoot = null, Material[] newMaterials = null)
   {
       if (mesh == null)
       {
           Debug.LogError("Mesh data is null");
           return;
       }
       Materials = newMaterials?.ToList();
       RootTransform = newRoot;
       
       BindPoses = mesh.bindposes.ToList();
       
       int vertCount = mesh.vertexCount / 3;
       Vertices = new List<Vector3>(vertCount);
       BoneWeights = new List<BoneWeight>(BindPoses == null ? 0 : vertCount);
       Normals = new List<Vector3>(vertCount);
       Colors = new List<Color>();
       Colors32 = new List<Color32>();
       Tangents = new List<Vector4>();
   
       
       mesh.GetVertices(Vertices);
       mesh.GetBoneWeights(BoneWeights);
       mesh.GetNormals(Normals);    
       mesh.GetColors(Colors);
       mesh.GetColors(Colors32);
       mesh.GetTangents(Tangents);
       
       // Initialize UV lists
       UV = new List<Vector2>();
       UV2 = new List<Vector2>();
       UV3 = new List<Vector2>();
       UV4 = new List<Vector2>();

       mesh.GetUVs(0, UV);
       mesh.GetUVs(1, UV2);
       mesh.GetUVs(2, UV3);
       mesh.GetUVs(3, UV4);

       SubMeshes = new List<List<int>>(mesh.subMeshCount);

       for (int subMeshIdx = 0; subMeshIdx < mesh.subMeshCount; subMeshIdx++)
       {
	       int[] triangles = mesh.GetTriangles(subMeshIdx);
	       SubMeshes.Add(new List<int>(triangles));
       }

       if (BindPoses.Count == 0) BindPoses = null;
       if (Normals.Count == 0) Normals = null;
       if (Colors.Count == 0) Colors = null;
       if (Colors32.Count == 0) Colors32 = null;
       if (UV.Count == 0) UV = null;
       if (UV2.Count == 0) UV2 = null;
       if (UV3.Count == 0) UV3 = null;
       if (UV4.Count == 0) UV4 = null;
       if (Tangents.Count == 0) Tangents = null;
       if (BoneWeights.Count == 0) BoneWeights = null;
   }
    
    public Vector3 GetVerticeWorldPos(int index)
    {
        Vector3 position = Vertices[index];

        if (BoneWeightsExists)
        {
            BoneWeight boneWeight = BoneWeights[index];
            Vector3 pointWorldPosition = Vector3.zero;

            if (boneWeight.weight0 > 0f)
                pointWorldPosition += PointsLtoW[boneWeight.boneIndex0].MultiplyPoint3x4(position) * boneWeight.weight0;
            if (boneWeight.weight1 > 0f)
                pointWorldPosition += PointsLtoW[boneWeight.boneIndex1].MultiplyPoint3x4(position) * boneWeight.weight1;
            if (boneWeight.weight2 > 0f)
                pointWorldPosition += PointsLtoW[boneWeight.boneIndex2].MultiplyPoint3x4(position) * boneWeight.weight2;
            if (boneWeight.weight3 > 0f)
                pointWorldPosition += PointsLtoW[boneWeight.boneIndex3].MultiplyPoint3x4(position) * boneWeight.weight3;

            return pointWorldPosition;
        }
        return LtoW.MultiplyPoint3x4(position);
    }
    
    
    // Calculates Local to World transformation matrices for Bones and computes world pos of all vertices
    public void SetLtoWMatrix(List<Transform> bones)
    {
        if (BoneWeightsExists && (bones == null || BindPoses == null || bones.Count != BindPoses.Count))
            Debug.LogError("Bones and Bindposes must be non-null and of equal length.");

        if (Vertices == null)
            Debug.LogError("Vertices must be non-null.");

        VerticesWorldPos = new List<Vector3>(Vertices.Count);
        for (int i = 0; i < Vertices.Count; i++)
        {
	        VerticesWorldPos.Add(Vector3.zero); // Pre-initialize with default values
        }

        // If the model is skinned
        if (BoneWeightsExists)
        {
            PointsLtoW = new List<Matrix4x4>(bones.Count);
            for (int i = 0; i < bones.Count; i++)
            {
                Transform bone = bones[i];
                PointsLtoW.Add(bone != null ? bone.localToWorldMatrix * BindPoses[i] : new Matrix4x4());
            }
        }
        else
        {
            LtoW = RootTransform.localToWorldMatrix;
        }
        
        Parallel.For(0, Vertices.Count, i =>
        {
            VerticesWorldPos[i] = GetVerticeWorldPos(i);
        });
    }

    public List<int> DuplicateVerticesData(List<int> verticeIndexes)
    {
	    List<int> newVerticeIndexes = new List<int>(verticeIndexes.Count);

	    int newCount = Vertices.Count + verticeIndexes.Count;
	    Vertices.Capacity = newCount;
	    VerticesWorldPos.Capacity = newCount;
	    if (NormalsExists) Normals.Capacity = newCount;
	    if (ColorsExists) Colors.Capacity = newCount;
	    if (Colors32Exists) Colors32.Capacity = newCount;
	    if (UVExists) UV.Capacity = newCount;
	    if (UV2Exists) UV2.Capacity = newCount;
	    if (UV3Exists) UV3.Capacity = newCount;
	    if (UV4Exists) UV4.Capacity = newCount;
	    if (TangentsExists) Tangents.Capacity = newCount;
	    if (BoneWeightsExists) BoneWeights.Capacity = newCount;

	    foreach (int i in verticeIndexes)
	    {
		    newVerticeIndexes.Add(Vertices.Count);

		    // Add vertex data
		    Vertices.Add(Vertices[i]);
		    VerticesWorldPos.Add(VerticesWorldPos[i]);

		    if (NormalsExists) Normals.Add(Normals[i]);
		    if (ColorsExists) Colors.Add(Colors[i]);
		    if (Colors32Exists) Colors32.Add(Colors32[i]);
		    if (UVExists) UV.Add(UV[i]);
		    if (UV2Exists) UV2.Add(UV2[i]);
		    if (UV3Exists) UV3.Add(UV3[i]);
		    if (UV4Exists) UV4.Add(UV4[i]);
		    if (TangentsExists) Tangents.Add(Tangents[i]);
		    if (BoneWeightsExists) BoneWeights.Add(BoneWeights[i]);
	    }

	    return newVerticeIndexes;
    }

    // Method for duplicating vertices from a nested list of vertex indices
    public Tuple<List<List<int>>, int> DuplicateVerticesFromNestedList(List<List<int>> verticeIndexes)
    {
	    int allCount = 0;
	    List<List<int>> newVerticeIndexes = new List<List<int>>();
	    for (int iV = 0; iV < verticeIndexes.Count; iV++)
	    {
		    allCount += verticeIndexes[iV].Count;
		    List<int> newIndexes = new List<int>();
		    foreach (int i in verticeIndexes[iV])
		    {
			    newIndexes.Add(Vertices.Count);
			    Vertices.Add(Vertices[i]);
			    VerticesWorldPos.Add(VerticesWorldPos[i]);
			    if (NormalsExists)
				    Normals.Add(Normals[i]);
			    if (ColorsExists)
				    Colors.Add(Colors[i]);
			    if (Colors32Exists)
				    Colors32.Add(Colors32[i]);
			    if (UVExists)
				    UV.Add(UV[i]);
			    if (UV2Exists)
				    UV2.Add(UV2[i]);
			    if (UV3Exists)
				    UV3.Add(UV3[i]);
			    if (UV4Exists)
				    UV4.Add(UV4[i]);
			    if (TangentsExists)
				    Tangents.Add(Tangents[i]);
			    if (BoneWeightsExists)
				    BoneWeights.Add(BoneWeights[i]);
		    }
		    newVerticeIndexes.Add(newIndexes);
	    }
	    return Tuple.Create(newVerticeIndexes, allCount);
    }
    public void SetVerticesNormalsAndUVs(List<List<int>> verticeIndexes, List<Vector3> newNormals, List<List<Vector2>> capsUVList)
    {
	    if (!NormalsExists && !UVExists)
		    return; // Early exit if neither normals nor UVs are needed

	    for (int iV = 0; iV < verticeIndexes.Count; iV++)
	    {
		    var currentIndices = verticeIndexes[iV];
		    var currentUVs = capsUVList[iV];
		    bool hasValidNormal = NormalsExists && newNormals[iV].magnitude != 0f;

		    for (int i = 0; i < currentIndices.Count; i++)
		    {
			    int iP = currentIndices[i];
			    if (hasValidNormal)
				    Normals[iP] = newNormals[iV];
			    if (UVExists)
				    UV[iP] = currentUVs[i];
		    }
	    }
    }
    
    public void DuplicateTriangles(List<List<int>> newTriangleIndexes, int indexShift)
    {
	    foreach (var triangle in newTriangleIndexes)
	    {
		    for (int i = 0; i < triangle.Count; i++)
		    {
			    triangle[i] += indexShift;
		    }
	    }
    }
    
    public void AddNewSubmeshs(List<List<int>> addTriangles, Material capMaterial)
    {
	    List<int> newTriangles = new List<int>();
	    foreach (var triangles in addTriangles)
	    {
		    newTriangles.AddRange(triangles);
	    }
	    SubMeshes.Add(newTriangles);
		
	    if (MaterialsExists)
		    Materials.Add(capMaterial);			
    }

    public void AddVertex(int v1, int v2, float ratio)
    {
        // Add Vertex
        Vector3 newVertex = Vector3.Lerp(Vertices[v1], Vertices[v2], ratio);
        Vertices.Add(newVertex);
        
        if (NormalsExists)
		{
			Vector3 nFrom = Normals[v1];
			Vector3 nTo = Normals[v2];
			Vector3 nNew = Vector3.Slerp(nFrom, nTo, ratio);
			Normals.Add(nNew);
		}

		if (ColorsExists)
		{
			Color colorFrom = Colors[v1];
			Color colorTo = Colors[v2];
			Color colorNew = Color.Lerp(colorFrom, colorTo, ratio);
			Colors.Add(colorNew);
		}
		if (Colors32Exists)
		{
			Color32 colorFrom = Colors32[v1];
			Color32 colorTo = Colors32[v2];
			Color32 colorNew = Color32.Lerp(colorFrom, colorTo, ratio);
			Colors32.Add(colorNew);
		}

		if (UVExists)
		{
			AddValue(UV, v1, v2, ratio);
		}
		if (UV2Exists)
		{
			AddValue(UV2, v1, v2, ratio);
		}
		if (UV3Exists)
		{
			AddValue(UV3, v1, v2, ratio);
		}
		if (UV4Exists)
		{
			AddValue(UV4, v1, v2, ratio);
		}

		if (TangentsExists)
		{
			Vector4 vFrom = Tangents[v1];
			Vector4 vTo = Tangents[v2];
			Vector4 vNew = Vector4.Lerp(vFrom, vTo, ratio);
			Tangents.Add(vNew);
		}

		if (BoneWeightsExists)
		{
			var w1 = BoneWeights[v1];
			var w2 = BoneWeights[v2];

			var ws = new Dictionary<int, float>();
			float ratioOut = 1 - ratio;

			if (w1.weight0 != 0) ws.Add(w1.boneIndex0, w1.weight0 * ratio);
			if (w1.weight1 != 0) ws.Add(w1.boneIndex1, w1.weight1 * ratio);
			if (w1.weight2 != 0) ws.Add(w1.boneIndex2, w1.weight2 * ratio);
			if (w1.weight3 != 0) ws.Add(w1.boneIndex3, w1.weight3 * ratio);

			if (w2.weight0 != 0)
			{
				float fA;
				ws.TryGetValue(w2.boneIndex0, out fA);
				ws[w2.boneIndex0] = fA + w2.weight0 * ratioOut;
			}
			if (w2.weight1 != 0)
			{
				float fA;
				ws.TryGetValue(w2.boneIndex1, out fA);
				ws[w2.boneIndex1] = fA + w2.weight1 * ratioOut;
			}
			if (w2.weight2 != 0)
			{
				float fA;
				ws.TryGetValue(w2.boneIndex2, out fA);
				ws[w2.boneIndex2] = fA + w2.weight2 * ratioOut;
			}
			if (w2.weight3 != 0)
			{
				float fA;
				ws.TryGetValue(w2.boneIndex3, out fA);
				ws[w2.boneIndex3] = fA + w2.weight3 * ratioOut;
			}

			var newBoneWeight = new BoneWeight();
			var wsArr = ws
				.Where(v => v.Value != 0)
				.Take(4)
				.OrderByDescending(v => v.Value)
				.ToArray();
			KeyValuePair<int, float>[] wsArr4 = new KeyValuePair<int, float>[4];
			Array.Copy(wsArr, wsArr4, wsArr.Length);
			
			float weightSum = 0;
			weightSum += wsArr4[0].Value;
			weightSum += wsArr4[1].Value;
			weightSum += wsArr4[2].Value;
			weightSum += wsArr4[3].Value;

			float weightRatio = 1 / weightSum;

			if (wsArr.Length > 0)
			{
				newBoneWeight.boneIndex0 = wsArr[0].Key;
				newBoneWeight.weight0 = wsArr[0].Value * weightRatio;
			}
			if (wsArr.Length > 1)
			{
				newBoneWeight.boneIndex1 = wsArr[1].Key;
				newBoneWeight.weight1 = wsArr[1].Value * weightRatio;
			}
			if (wsArr.Length > 2)
			{
				newBoneWeight.boneIndex2 = wsArr[2].Key;
				newBoneWeight.weight2 = wsArr[2].Value * weightRatio;
			}
			if (wsArr.Length > 3)
			{
				newBoneWeight.boneIndex3 = wsArr[3].Key;
				newBoneWeight.weight3 = wsArr[3].Value * weightRatio;
			}

			BoneWeights.Add(newBoneWeight);
		}
		VerticesWorldPos.Add(GetVerticeWorldPos(VerticesWorldPos.Count));
    }

    private static void AddValue(List<Vector2> vectors, int v1, int v2, float ratio)
    {
	    Vector2 newVal = Vector2.Lerp(vectors[v1], vectors[v2], ratio);
	    vectors.Add(newVal);
    }
    
    public Mesh GenerateMesh()
    {
	    Mesh mesh = new Mesh();
        
	    mesh.SetVertices(Vertices);
	    if (NormalsExists)
		    mesh.SetNormals(Normals);

	    if (ColorsExists)
		    mesh.SetColors(Colors);
	    if (Colors32Exists)
		    mesh.SetColors(Colors32);

	    if (UVExists)
		    mesh.SetUVs(0, UV);
	    if (UV2Exists)
		    mesh.SetUVs(1, UV2);
	    if (UV3Exists)
		    mesh.SetUVs(2, UV3);
	    if (UV4Exists)
		    mesh.SetUVs(3, UV4);

	    if (TangentsExists)
		    mesh.SetTangents(Tangents);
	    
	    if (BoneWeightsExists)
	    {
		    mesh.boneWeights = BoneWeights.ToArray();
		    mesh.bindposes = BindPoses.ToArray();
	    }
        
	    mesh.subMeshCount = SubMeshes.Count;
	    for (int subMeshIndex = 0; subMeshIndex < SubMeshes.Count; ++subMeshIndex)
		    mesh.SetTriangles(SubMeshes[subMeshIndex], subMeshIndex);

	    return mesh;
    }
}
