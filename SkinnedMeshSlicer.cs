using System;
using UnityEngine;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Plane = UnityEngine.Plane;
using Vector3 = UnityEngine.Vector3;

// Based on: https://github.com/DanniSchou/MeshSplitting/blob/master/Procedural%20Mesh%20Splitting%20-%20by%20Danni%20Schou.pdf
// Some Functions from UnitySkinnedMeshSlicer by MrForExample (MIT Liscense)
// https://github.com/MrForExample/UnitySkinnedMeshSlicer_3A/tree/75dc8da890caf9961f90465b056d6fe3da02252b
public class SkinnedMeshSlicer : MonoBehaviour
{
    public Transform ParentSlicedBones;
    public SkinnedMeshRenderer[] SkinnedMeshRenderers;
    public SliceJob[] SliceJobs;

    public enum CapMode
    {
        ALWAYS_ADD, // cap face will always be added
        NEVER_ADD, // do not add cap face to sliced meesh
        ADD_IF_CLOSED // only when necessary (default)
    };

    public CapMode capMode = CapMode.ADD_IF_CLOSED; 
    public Material capMaterial;
    
    public Plane Plane { get; private set; } // the plane used for slicing
    void Start()
    {
        // used to store all sliced bones after the slice function finishes
        ParentSlicedBones = new GameObject("ParentSlicedBones").transform;
        // finds all SMRs in current GameObjeect and store in an Array
        SkinnedMeshRenderers = GetComponentsInChildren<SkinnedMeshRenderer>();
        // Create an array that stores each SkinnedMeshRenderer as a SliceJob Instance
        SliceJobs = SkinnedMeshRenderers.Select(smr => new SliceJob(this, smr)).ToArray();
    }
    
    // Stores the state of each SkinnedMeshRenderer that needs to be sliced.
    // we need this action to be quick, so having a way to decouple the calculations until a SkinnedMeshRenderer finishes is the way to go
    public class SliceJob
    {
        private BoneManager _boneManager;
        private SkinnedMeshSlicer _sms;
        private SkinnedMeshRenderer _smr;
        public MeshData MeshDB { get; private set; }
        public List<Transform> AllRootBones { get; private set; }
        public bool IsSlicingComplete { get; private set; }
        
        public List<Transform> posInvisBones = new List<Transform>();
        public List<Transform> negInvisBones = new List<Transform>();

        
        public SliceJob(SkinnedMeshSlicer smsInst, SkinnedMeshRenderer smr)
        {
            MeshDB = new MeshData(mesh: smr.sharedMesh, smr.rootBone.parent, smr.sharedMaterials);
            
            AllRootBones = new List<Transform>();
            AllRootBones.Add(smr.rootBone);
            
            IsSlicingComplete = false;
            _sms = smsInst;
            _smr = smr;
            _boneManager = new BoneManager(smsInst, smr, MeshDB, this);
            
            if (MeshDB.BindPoses.Count != smr.bones.Length)
            {
                Debug.LogError($"Bone count ({smr.bones.Length}) does not match bind pose count ({MeshDB.BindPoses.Count}).");
            }
        }

        // 1. Need to separate all bones from the mesh
        public void SliceTargetByPlane()
        {
            _boneManager.GetSectionsBones();
            if (_boneManager.IntersectingBones.Count != 0)
            {
                _boneManager.SeparateBones();

                MeshDB.SetLtoWMatrix(_boneManager.AllBones);
                
                ThreadPool.QueueUserWorkItem(new WaitCallback(SliceMesh), this); // Main Function to Slice Mesh
            }
            IsSlicingComplete = true;
        }


        private void SliceMesh(object obj)
        {
            DistinguishBothSideIndices();

            // Process the side with fewer vertices
            var points = MeshDB.posPoints.Count > MeshDB.negPoints.Count ? MeshDB.negPoints : MeshDB.posPoints;

            // Separate vertex weights for the selected side
            SeparateVerticesWeights(points);

            GetAllInvisBones(MeshDB.posPoints, posInvisBones, true);
            GetAllInvisBones(MeshDB.negPoints, negInvisBones, false);

            IsSlicingComplete = true;
        }
        
        /// <summary>
        /// Map the different side vertices bone weight to new bone that been created early
        /// </summary>
        void SeparateVerticesWeights(List<int> sideVertices)
        {
            foreach (int verticeIndex in sideVertices)
            {
                BoneWeight boneWeight = MeshDB.BoneWeights[verticeIndex];
                boneWeight.boneIndex0 = _boneManager.BoneMap[_boneManager.AllBones[boneWeight.boneIndex0]];
                if (boneWeight.weight1 > 0f)
                    boneWeight.boneIndex1 = _boneManager.BoneMap[_boneManager.AllBones[boneWeight.boneIndex1]];
                if (boneWeight.weight2 > 0f)
                    boneWeight.boneIndex2 = _boneManager.BoneMap[_boneManager.AllBones[boneWeight.boneIndex2]];
                if (boneWeight.weight3 > 0f)
                    boneWeight.boneIndex3 = _boneManager.BoneMap[_boneManager.AllBones[boneWeight.boneIndex3]];
                MeshDB.BoneWeights[verticeIndex] = boneWeight;
            }
        }
        
        /// <summary>
        /// Find bones that have no weight influences for provided vertices
        /// </summary>
        /// <param name="sideVertices"> Vertices on one side of slice plane</param>
        /// <param name="isPos"> If the provided vertices is on the postive side of the slice plane </param>
        void GetAllInvisBones(List<int> sideVertices, List<Transform> invisBones, bool isPos)
        {
            var visibleBoneIndexes = new HashSet<int>();
            foreach (int verticeIndex in sideVertices)
            {
                BoneWeight boneWeight = MeshDB.BoneWeights[verticeIndex];

                visibleBoneIndexes.Add(boneWeight.boneIndex0);
                if (boneWeight.weight1 > 0f)
                    visibleBoneIndexes.Add(boneWeight.boneIndex1);
                if (boneWeight.weight2 > 0f)
                    visibleBoneIndexes.Add(boneWeight.boneIndex2);
                if (boneWeight.weight3 > 0f)
                    visibleBoneIndexes.Add(boneWeight.boneIndex3);
            }
            
            var sideBonesIndexRange = isPos == MeshDB.posPoints.Count > MeshDB.negPoints.Count ? new int[2]{0, _boneManager.BoneSliceIndex} : new int[2]{_boneManager.BoneSliceIndex, _boneManager.AllBones.Count};
            for (int i = sideBonesIndexRange[0]; i < sideBonesIndexRange[1]; i++)
            {
                if (_boneManager.AllBones[i] != null && !visibleBoneIndexes.Contains(i))
                    invisBones.Add(_boneManager.AllBones[i]);
            }
        }

        /// <summary>
        /// Determine which vertices and triangles lie on what side of plane
        /// Creates caps for sliced mesh for any gaps that are created
        ///
        /// Categorize by pos and neg side of plane
        /// Categorize triangles by pos side, neg side, or intersecting
        /// 
        /// </summary>
        public void DistinguishBothSideIndices()
        {
            bool[] verticesSides;
            ClassifyVertices(out MeshDB.posPoints, out MeshDB.negPoints, out verticesSides);
            if (MeshDB.posPoints.Count == 0 && MeshDB.negPoints.Count == 0)
            {
                return;
            }
            // populates IntersectionEdges, slicedSectionEdgeIndexes, IntersectingPosTriangles, IntersectingNegTriangles
            ProcessMeshTriangles(verticesSides);
            GenerateMeshSections(out var sectionEdges);
            if (_sms.capMode != CapMode.NEVER_ADD)
            {
                GenerateCapFaces(sectionEdges);
            }

        }

        private void GenerateCapFaces(List<IndexVector> sectionEdges)
        {
            // Initialize lists for cap edges and triangles
            List<List<int>> posOrderedCapEdges = new List<List<int>>();
            List<List<int>> posCapsTriangles = new List<List<int>>();
            List<List<int>> negOrderedCapEdges = new List<List<int>>();
            List<List<int>> negCapsTriangles = new List<List<int>>();

            // Find cap edges and duplicate vertices
            DivideDifferentEdge(sectionEdges, posOrderedCapEdges);
            posOrderedCapEdges = MeshDB.DuplicateVerticesFromNestedList(posOrderedCapEdges).Item1;
            
            // Create cap faces and calculate UVs
            List<List<Vector2>> capsUVList =
                CreateAllCaps(posOrderedCapEdges, posCapsTriangles, negCapsTriangles);

            // Duplicate data for the negative side
            var tupleData = MeshDB.DuplicateVerticesFromNestedList(posOrderedCapEdges);
            negOrderedCapEdges = tupleData.Item1;
            MeshDB.DuplicateTriangles(negCapsTriangles, tupleData.Item2);

            // Add new submeshes for the caps
            MeshDB.AddNewSubmeshs(posCapsTriangles, _sms.capMaterial);
            MeshDB.AddNewSubmeshs(negCapsTriangles, _sms.capMaterial);

            // Calculate normals for the caps
            List<Vector3> posCapNormal = new List<Vector3>();
            List<Vector3> negCapNormal = new List<Vector3>();
            CalculateCapNormalsAndSwitchCapSide(posCapsTriangles, negCapsTriangles, posCapNormal, negCapNormal,
                posOrderedCapEdges, negOrderedCapEdges);

            // Set normals and UVs for the caps
            MeshDB.SetVerticesNormalsAndUVs(posOrderedCapEdges, posCapNormal, capsUVList);
            MeshDB.SetVerticesNormalsAndUVs(negOrderedCapEdges, negCapNormal, capsUVList);

            // Update mesh data with cap vertices and triangles
            foreach (var capEdge in posOrderedCapEdges)
                MeshDB.posPoints.AddRange(capEdge);
            foreach (var capEdge in negOrderedCapEdges)
                MeshDB.negPoints.AddRange(capEdge);

            foreach (var capTriangles in posCapsTriangles)
                MeshDB.posTriangles.AddRange(capTriangles);
            foreach (var capTriangles in negCapsTriangles)
                MeshDB.negTriangles.AddRange(capTriangles);
        }

        /// <summary>
        /// Takes sectionEdges and organizes them into closed loops to fill gaps made by the sliced plane
        /// </summary>
        /// <param name="sectionEdges"> List of Pairs of vertices that represent the intersection made by the plane</param>
        /// <param name="orderedCapEdges"> Where the ordered loops of edges will be stored </param>
        void DivideDifferentEdge(List<IndexVector> sectionEdges, List<List<int>> orderedCapEdges)
        {
            List<Vector3> vertices = MeshDB.Vertices;

            // map vertices to their connected edges
            Dictionary<int, List<IndexVector>> vertexToEdges = new Dictionary<int, List<IndexVector>>();
            foreach (var edge in sectionEdges)
            {
                if (!vertexToEdges.ContainsKey(edge.From))
                    vertexToEdges[edge.From] = new List<IndexVector>();
                if (!vertexToEdges.ContainsKey(edge.To))
                    vertexToEdges[edge.To] = new List<IndexVector>();
                vertexToEdges[edge.From].Add(edge);
                vertexToEdges[edge.To].Add(edge);
            }

            // faster edge removal
            HashSet<IndexVector> sectionEdgesSet = new HashSet<IndexVector>(sectionEdges);

            // Process edges to build loops
            while (sectionEdgesSet.Count > 0)
            {
                List<int> nowOrderedCapEdge = new List<int>();
                IndexVector nowEdge = sectionEdgesSet.First();
                nowOrderedCapEdge.Add(nowEdge.From);
                nowOrderedCapEdge.Add(nowEdge.To);
                sectionEdgesSet.Remove(nowEdge);

                // Remove edge from dict
                vertexToEdges[nowEdge.From].Remove(nowEdge);
                vertexToEdges[nowEdge.To].Remove(nowEdge);

                // Build the loop by finding connected edges
                int currentVertex = nowEdge.To;
                while (true)
                {
                    IndexVector? nextEdge = FindConnectedEdge(vertexToEdges, currentVertex);
                    if (nextEdge == null)
                        break;

                    int nextVertex = (nextEdge.Value.From == currentVertex) ? nextEdge.Value.To : nextEdge.Value.From;
                    nowOrderedCapEdge.Add(nextVertex);

                    vertexToEdges[nextEdge.Value.From].Remove(nextEdge.Value);
                    vertexToEdges[nextEdge.Value.To].Remove(nextEdge.Value);
                    sectionEdgesSet.Remove(nextEdge.Value);

                    currentVertex = nextVertex;
                }

                // Check if the loop is closed or if ALWAYS_ADD is enabled
                if (nowOrderedCapEdge.Count > 2 &&
                    (Mathf.Approximately(
                         (vertices[nowOrderedCapEdge[0]] - vertices[nowOrderedCapEdge[^1]])
                         .magnitude, 0f) ||
                     _sms.capMode== CapMode.ALWAYS_ADD))
                {
                    orderedCapEdges.Add(nowOrderedCapEdge);
                }
            }
        }
        private IndexVector? FindConnectedEdge(Dictionary<int, List<IndexVector>> vertexToEdges, int currentVertex)
        {
            if (vertexToEdges.ContainsKey(currentVertex) && vertexToEdges[currentVertex].Count > 0)
            {
                return vertexToEdges[currentVertex][0];
            }

            return null;
        }
        

        private void GenerateMeshSections(out List<IndexVector> sectionEdges)
        {
            sectionEdges = new List<IndexVector>();
            // posIntersectionPoints stores all newly created vertex indices 
            List<int> posIntersectionPoints = new List<int>();
            foreach (var iv in MeshDB.IntersectionEdges)
            {
                posIntersectionPoints.Add(AddNewSectionVertices(iv.From, iv.To));
            }
            // Duplicate vertices for negative section of sliced mesh
            List<int> negIntersectionPoints = MeshDB.DuplicateVerticesData(posIntersectionPoints);
            
            // Add triangle to mesh for both sections
            AddSectionTrianglesInMesh(posIntersectionPoints, MeshDB.IntersectingPosTriangles, MeshDB.posTriangles);
            AddSectionTrianglesInMesh(negIntersectionPoints, MeshDB.IntersectingNegTriangles, MeshDB.negTriangles);
            
            // Create edges
            foreach (var iV in MeshDB.slicedSectionEdgeIndexes)
            {
                sectionEdges.Add(new IndexVector(posIntersectionPoints[iV.From], posIntersectionPoints[iV.To]));
            }
            
            MeshDB.posPoints.AddRange(posIntersectionPoints);
            MeshDB.negPoints.AddRange(negIntersectionPoints);
        }

        /// <summary>
        /// From one chosen vertice on the cap edge try to create triangles circly along the edge, create while delete those vertice in new triangles,
        /// if can't create triangle on some vertice, then switch that chosen vertice to this new vertice, 
        /// then continue loop around until the cap is filled with triangles
        /// </summary>
        /// <param name="capEdge">Edge of cap</param>
        /// <param name="capVertices2D">Vertices position in 2D space</param>
        /// <param name="clockWise">The direction for create triangles</param>
        /// <returns>Triangles been create</returns>
        List<int> FillCapByTriangles(List<int> capEdge, List<Vector2> capVertices2D, bool clockWise)
        {
            List<int> newTriangles = new List<int>();
            int nowIndex = 0;
            int loopCounter = 0;
            while (capEdge.Count > 2 && loopCounter < capEdge.Count)
            {
                loopCounter++;
                int counterSub1 = nowIndex - 2 < 0 ? capEdge.Count + nowIndex - 2 : nowIndex - 2;
                int counterIndex = nowIndex - 1 < 0 ? capEdge.Count - 1 : nowIndex - 1;
                while (counterSub1 != nowIndex && capEdge.Count > 2)
                {
                    Vector2 v1 = capVertices2D[counterSub1];
                    Vector2 v2 = capVertices2D[counterIndex];

                    Vector3 vA = v1 - capVertices2D[nowIndex];
                    Vector3 vB = v2 - capVertices2D[nowIndex];
                    Vector3 vC = Vector3.Cross(vA, vB);

                    if (clockWise ? vC.z >= 0f : vC.z <= 0f)
                    {
                        newTriangles.Add(capEdge[nowIndex]);
                        newTriangles.Add(capEdge[counterSub1]);
                        newTriangles.Add(capEdge[counterIndex]);
                        capEdge.RemoveAt(counterIndex);
                        capVertices2D.RemoveAt(counterIndex);
                        if (counterIndex < nowIndex)
                            nowIndex--;
                        if (counterSub1 == capEdge.Count)
                            counterSub1--;
                        loopCounter = 0;
                    }
                    else
                    {
                        nowIndex = counterIndex;
                        break;
                    }

                    counterIndex = counterSub1;
                    counterSub1--;
                    if (counterSub1 < 0)
                        counterSub1 = capEdge.Count - 1;
                }
            }

            return newTriangles;
        }

        List<List<Vector2>> CreateAllCaps(List<List<int>> posOrderedCapEdges, List<List<int>> posCapsTriangles,
            List<List<int>> negCapsTriangles)
        {
            List<List<Vector2>> capsUVList = new List<List<Vector2>>(), capsVertices2D = new List<List<Vector2>>();
            foreach (var edge in posOrderedCapEdges)
            {
                var capVertices2D = ConvertModalV3ToPlaneV2(edge);
                var newTriangles1 = FillCapByTriangles(new List<int>(edge), new List<Vector2>(capVertices2D), true);
                var newTriangles2 = FillCapByTriangles(new List<int>(edge), new List<Vector2>(capVertices2D), false);
                // Since we are not sure about loop direction we record is clockWise or not, so we do both, choose the cap that fully filled with triangles
                var capTriangles = newTriangles1.Count > newTriangles2.Count ? newTriangles1 : newTriangles2;
                posCapsTriangles.Add(capTriangles);
                capsVertices2D.Add(capVertices2D);
            }

            // Create other side of cap mesh's triangles, the winding order of triangle need be reversed
            foreach (var capTriangles in posCapsTriangles)
            {
                var newCapTriangles = new List<int>();
                for (int i = 0; i < capTriangles.Count; i += 3)
                {
                    newCapTriangles.Add(capTriangles[i]);
                    newCapTriangles.Add(capTriangles[i + 2]);
                    newCapTriangles.Add(capTriangles[i + 1]);
                }

                negCapsTriangles.Add(newCapTriangles);
            }

            // Calculate the UV for all caps vertices by use the vertices 2D position get from above, shift cap's edge on the UV axis, then scale it to 1;
            foreach (var capVertice2D in capsVertices2D)
            {
                List<Vector2> capUV = new List<Vector2>();
                float wMax, wMin, hMax, hMin;
                wMax = hMax = Mathf.Infinity;
                wMin = hMin = Mathf.NegativeInfinity;
                foreach (var v in capVertice2D)
                {
                    if (v.x > wMax) wMax = v.x;
                    if (v.x < wMin) wMin = v.x;
                    if (v.y > hMax) hMax = v.y;
                    if (v.y < hMin) hMin = v.y;
                }

                float sizeX = wMax - wMin;
                float sizeY = hMax - hMin;
                float scale = Mathf.Max(sizeX, sizeY);

                Vector2 vShift = new Vector2(wMin + (sizeX - scale) / 2, hMin + (sizeY - scale) / 2);

                foreach (var v in capVertice2D)
                    capUV.Add((v - vShift) / scale);

                capsUVList.Add(capUV);
            }

            return capsUVList;
        }

        /// <summary>
        /// Transfom vertices from modal space to plane space and convert them to List<Vector2>
        /// </summary>
        List<Vector2> ConvertModalV3ToPlaneV2(List<int> pointsIndexes)
        {
            var v2s = new List<Vector2>();
            var rotation = Quaternion.FromToRotation(_sms.Plane.normal, Vector3.forward);

            foreach (int i in pointsIndexes)
                v2s.Add(rotation * MeshDB.VerticesWorldPos[i]);
            return v2s;
        }
        
         void CalculateCapNormalsAndSwitchCapSide(List<List<int>> posCapsTriangles, List<List<int>> negCapsTriangles, List<Vector3> posCapNormals, List<Vector3> negCapNormals, List<List<int>> posOrderedCapEdges, List<List<int>> negOrderedCapEdges)
        {
            for (int iC = 0; iC < posCapsTriangles.Count; iC++)
            {
                var triangles = posCapsTriangles[iC];
                Vector3 posCapNormal = Vector3.zero;
                if (triangles.Count > 2)
                {     
                    // Winding order of triangle is clockwise order correspond to triangle's front face
                    var v1 = MeshDB.Vertices[triangles[0]];
                    var v2 = MeshDB.Vertices[triangles[1]];
                    var v3 = MeshDB.Vertices[triangles[2]];
                    var dir1 = v2 - v1;
                    var dir2 = v3 - v1;
                    posCapNormal = Vector3.Cross(dir1, dir2).normalized;

                    v1 = MeshDB.VerticesWorldPos[triangles[0]];
                    v2 = MeshDB.VerticesWorldPos[triangles[1]];
                    v3 = MeshDB.VerticesWorldPos[triangles[2]];
                    dir1 = v2 - v1;
                    dir2 = v3 - v1;
                    // The neg side cap need face the same direction as slice plane's normal, when direction don't fit then switch the cap side
                    if (Vector3.Dot(Vector3.Cross(dir1, dir2).normalized, _sms.Plane.normal) > 0f)
                    {
                        posCapNormal = -posCapNormal;

                        var tmp = new List<int>(posOrderedCapEdges[iC]);
                        posOrderedCapEdges[iC] = negOrderedCapEdges[iC];
                        negOrderedCapEdges[iC] = tmp;
                        tmp = new List<int>(posCapsTriangles[iC]);
                        posCapsTriangles[iC] = negCapsTriangles[iC];
                        negCapsTriangles[iC] = tmp;                    
                    }
                }
                posCapNormals.Add(posCapNormal);
                negCapNormals.Add(-posCapNormal);
            }
        }

        /// <summary>
        /// For eacch subMesh and for each sectionTriangle, take informatioon from sectionTriangle (fixed or dynamic indices) and adds the new triangle indices to their correct SubMesh.
        /// </summary>
        /// <param name="sectionVertices"> List of vertices for currennt section (postive or neg) of sliced mesh</param>
        /// <param name="sectionTrianglesBySubMesh">Each submesh's list of triangles</param>
        /// <param name="sideTriangles">All </param>
        void AddSectionTrianglesInMesh(List<int> sectionVertices, List<List<SectionTriangle>> sectionTrianglesBySubMesh, List<int> sideTriangles)
        {
            for (int subMeshIndex = 0; subMeshIndex < sectionTrianglesBySubMesh.Count; ++subMeshIndex)
            {
                foreach (var sectionTriangle in sectionTrianglesBySubMesh[subMeshIndex])
                {
                    int[] vertexIndices = new int[3];
                    foreach (int i in sectionTriangle.dynamicIndexes)
                    {
                        vertexIndices[i] = sectionVertices[sectionTriangle.indexes[i]];
                    }
                    foreach (int i in sectionTriangle.fixedIndexes)
                    {
                        vertexIndices[i] = sectionTriangle.indexes[i];
                    }
                    MeshDB.SubMeshes[subMeshIndex].AddRange(vertexIndices);
                    sideTriangles.AddRange(vertexIndices);
                }
            }
        }
        
        /// <summary>
        /// Need to find the intersection point given two vertices
        /// Create a new vertex at the point where intersection occured between the intersected edge
        /// </summary>
        /// <param name="v1"> vertex 1 of intersected edge </param>
        /// <param name="v2"> vertex 2 of intersected edge </param>
        /// <returns>new Index of the added Vertex</returns>
        public int AddNewSectionVertices(int v1, int v2)
        {
            int n = MeshDB.Vertices.Count;

            Vector3 v1_pos = MeshDB.VerticesWorldPos[v1];
            Vector3 diff = MeshDB.VerticesWorldPos[v2] - v1_pos;
            
            _sms.Plane.Raycast(new Ray(v1_pos, diff), out float distance);
            // normalize the intersection distance to the length of the edge
            var ratio = distance / diff.magnitude;
            MeshDB.AddVertex(v1, v2, ratio); // This populates all other Lists that may need the Vertex information
            return n;
        }
        
        /// <summary>
        /// Iterate through all vertices and checks which side of plane they lie on
        /// 
        /// </summary>
        /// <param name="posPoints"> Vertices on pos side</param>
        /// <param name="negPoints"> Vertices on negative side</param>
        /// <param name="verticesSides"> Differentiates all vertices for positive or negative</param>
        private void ClassifyVertices(out List<int> posPoints, out List<int> negPoints, out bool[] verticesSides)
        {
            int vertexCount = MeshDB.Vertices.Count;
            posPoints = new List<int>(vertexCount);
            negPoints = new List<int>(vertexCount);
            verticesSides = new bool[vertexCount]; // true if positive, false if negative

            for (int i = 0; i < vertexCount; i++)
            {
                bool side = _sms.Plane.GetSide(MeshDB.VerticesWorldPos[i]);
                verticesSides[i] = side;
                if (side)
                    posPoints.Add(i);
                else
                    negPoints.Add(i);
            }
            Debug.Log($"Number of posPoints is: {posPoints.Count}, negPoints is: {negPoints.Count}");
        }
    
        /// <summary>
        /// Iterate through each submesh and process each of their triangles 
        /// </summary>
        /// <param name="verticesSides">
        /// Note: verticeSides correlate to each vertex in MeshDB.Vertices.
        ///       Subtriangles also use the same vertex ordering so indices 0,1,2 in MeshDB.Vertices refer to triangle one
        ///       This also means that all subTriangles follow consistent global indexing where each index refers to the same vertex in MeshDB.Vertices array
        ///
        /// Ex: SubMesh0: subTriangles [1, 2, 3, 4, 5, 6]
        ///     SubMesh1: subTriangles [0, 1, 2, 7, 8, 9]
        /// These subTriangles will use their indices to check verticesSides to determine whether their vertex is above or below the slicing plane
        /// </param>
        private void ProcessMeshTriangles(bool[] verticesSides)
        {
            if (verticesSides == null)
            {
                Debug.LogError($"{nameof(verticesSides)} is null.");
            }

            MeshDB.IntersectionEdges = new List<IndexVector>();
            MeshDB.slicedSectionEdgeIndexes = new List<IndexVector>();
            MeshDB.IntersectingPosTriangles= new List<List<SectionTriangle>>(MeshDB.SubMeshes.Count);
            MeshDB.IntersectingNegTriangles= new List<List<SectionTriangle>>(MeshDB.SubMeshes.Count);
            
            MeshDB.posTriangles = new List<int>(MeshDB.Vertices.Count);
            MeshDB.negTriangles = new List<int>(MeshDB.Vertices.Count);
            
            // go through each submesh
            for (int subMeshIdx = 0; subMeshIdx < MeshDB.SubMeshes.Count; subMeshIdx++)
            { 
                List<int> subTriangles = MeshDB.SubMeshes[subMeshIdx];
                if (subTriangles == null || subTriangles.Count % 3 != 0)
                {
                    Debug.LogWarning($"Invalid triangle list in submesh {subMeshIdx}.");
                    continue;
                }
                // Initialize lists for this submesh
                MeshDB.IntersectingPosTriangles.Add(new List<SectionTriangle>());
                MeshDB.IntersectingNegTriangles.Add(new List<SectionTriangle>());

                // each triangle represent three coonsecutive indices in subTriangles
                for (int triangleIndex = subTriangles.Count - 3; triangleIndex >= 0; triangleIndex -= 3)
                {
                    ProcessTriangle(subMeshIdx, subTriangles, triangleIndex, verticesSides);
                }
            }
            Debug.Log($"Number of pos triangles is: {MeshDB.IntersectingPosTriangles.Count}");
            Debug.Log($"Number of neg triangles is: {MeshDB.IntersectingNegTriangles.Count}");
            Debug.Log($"Number of IntersectingPosTriangles is: {MeshDB.IntersectingPosTriangles[0].Count}");
            Debug.Log($"Number of IntersectingNegTriangles is: {MeshDB.IntersectingNegTriangles[0].Count}");
        }

        /// <summary>
        /// Distribute the triangles into three categoriees (Pos, Neg, Intersecting) 
        /// </summary>
        /// <param name="subMeshIdx">Index of current subMesh </param>
        /// <param name="subTriangles"> a List of all triangles within a subMesh </param>
        /// <param name="triangleIdx">Refers to the first index of the 3 indices within subTriangles array.</param>
        /// <param name="verticesSides">an array that provides global vertex side (either pos/neg) </param>
        private void ProcessTriangle(int subMeshIdx, List<int> subTriangles, int triangleIdx, bool[] verticesSides)
        {
           var currTriangle = new SliceableTriangle(subTriangles[triangleIdx], subTriangles[triangleIdx + 1], subTriangles[triangleIdx + 2]);
           
           bool side1 = verticesSides[currTriangle.i1];
           bool side2 = verticesSides[currTriangle.i2];
           bool side3 = verticesSides[currTriangle.i3];
           
           bool allPos = side1 && side2 && side3;
           bool allNeg = !side1 && !side2 && !side3;

           if (allPos)
           {
               MeshDB.posTriangles.Add(currTriangle.i1);
               MeshDB.posTriangles.Add(currTriangle.i2);
               MeshDB.posTriangles.Add(currTriangle.i3);
           }
           else if (allNeg)
           {
               MeshDB.negTriangles.Add(currTriangle.i1);
               MeshDB.negTriangles.Add(currTriangle.i2);
               MeshDB.negTriangles.Add(currTriangle.i3);
           }
           else
           {
               currTriangle.DivideByPlane(MeshDB, subMeshIdx, side1, side2, side3);
               subTriangles.RemoveRange(triangleIdx, 3);
           }
        }
        
        public void Cleanup()
        {
            _smr.bones = _boneManager.AllBones.ToArray();
            _smr.sharedMaterials = MeshDB.Materials.ToArray();
            _smr.sharedMesh = MeshDB.GenerateMesh();
            
            Mesh mesh = _smr.sharedMesh;
            Debug.Log($"Vertices: {mesh.vertexCount}");
            Debug.Log($"Bone Weights: {mesh.boneWeights.Length}");
            Debug.Log($"Bind Poses: {mesh.bindposes.Length}");
            Debug.Log($"Normals: {mesh.normals.Length}");
            Debug.Log($"UVs: {mesh.uv.Length}");
            
            BoneWeight[] boneWeights = mesh.boneWeights;
            for (int i = 0; i < boneWeights.Length; i++)
            {
                Debug.Log($"Vertex {i}: Bone Indices: {boneWeights[i].boneIndex0}, {boneWeights[i].boneIndex1}, {boneWeights[i].boneIndex2}, {boneWeights[i].boneIndex3}");
                Debug.Log($"Vertex {i}: Bone Weights: {boneWeights[i].weight0}, {boneWeights[i].weight1}, {boneWeights[i].weight2}, {boneWeights[i].weight3}");
            }

            // Find new root bones and its childs, separate them, and delete useless invisible bones and its childs
            var invisibleBones = new List<Transform>(posInvisBones);
            invisibleBones.AddRange(negInvisBones);
            foreach (var bone in invisibleBones)
                bone.gameObject.SetActive(false);
            for (int i = AllRootBones.Count - 1; i >= 0 ; i--)
                FindNewRootInChilds(AllRootBones[i]);
            for (int i = 1; i < AllRootBones.Count; i++)
                AllRootBones[i].SetParent(_sms.ParentSlicedBones);
            foreach (var bone in invisibleBones)
            {
                int i = _boneManager.AllBones.IndexOf(bone);
                _boneManager.AllBones[i] = null;
                
                i = AllRootBones.IndexOf(bone);
                if (i >= 0)
                    AllRootBones.RemoveAt(i);

                Destroy(bone.gameObject);
            }
            // Delete excess but useless physical components for both old bones and new bones 
            List<Transform> oldHideBones;
            List<Transform> newHideBones;
            if (MeshDB.posPoints.Count > MeshDB.negPoints.Count)
            {
                oldHideBones = _boneManager.NegBones.ToList();
                newHideBones = _boneManager.PosBones.ToList();
            }
            else
            {
                oldHideBones = _boneManager.PosBones.ToList();
                newHideBones = _boneManager.NegBones.ToList();
            }
            for (int i = 0; i < newHideBones.Count; i++)
                newHideBones[i] = _boneManager.AllBones[_boneManager.BoneMap[newHideBones[i]]];
            DisableBonesPhysical(oldHideBones);
            DisableBonesPhysical(newHideBones);
            // Delete the character joint in all bones that no longer useful
            foreach (var bone in _boneManager.AllBones)
            {
                CharacterJoint cj;
                if (bone != null && bone.TryGetComponent<CharacterJoint>(out cj))
                {
                    if (cj.connectedBody == null || AllRootBones.Contains(bone))
                        Destroy(cj);
                }
            } 
        }
        
        void DisableBonesPhysical(List<Transform> bones)
        {
            foreach (var bone in bones)
            {
                if (bone != null && !AllRootBones.Contains(bone))
                {      
                    CharacterJoint cj;
                    if (bone.TryGetComponent<CharacterJoint>(out cj))
                        Destroy (cj);
                    Collider col;
                    if (bone.TryGetComponent<Collider>(out col))
                        Destroy (col);    
                    Rigidbody rg;
                    if (bone.TryGetComponent<Rigidbody>(out rg))
                        Destroy(rg);
                }
            }
        }
        
        void FindNewRootInChilds(Transform parentBone)
        {
            bool parentAcitve = parentBone.gameObject.activeSelf;
            foreach (Transform bone in parentBone)
            {
                if (!parentAcitve && bone.gameObject.activeSelf && _boneManager.AllBones.Contains(bone))
                    AllRootBones.Add(bone);
                FindNewRootInChilds(bone);
            }
        }      
    }
    
    public class BoneManager
    {
        private SkinnedMeshRenderer smr;
        private SkinnedMeshSlicer sms;
        private MeshData meshData; // used to store all information about the current sms
        public List<Transform> AllBones { get; private set; }

        private SliceJob _sliceJob;
        
        public HashSet<Transform> IntersectingBones { get; private set; }
        public HashSet<Transform> PosBones { get; private set; }
        public HashSet<Transform> NegBones { get; private set; }
        public Dictionary<Transform, int> BoneMap { get; private set; }

        public int BoneSliceIndex;
        public BoneManager(SkinnedMeshSlicer smsInst, SkinnedMeshRenderer smrInst, MeshData sharedMeshData, SliceJob sliceJob)
        {
            smr = smrInst;
            sms = smsInst;
            _sliceJob = sliceJob;
            
            meshData = sharedMeshData;
            
            IntersectingBones = new HashSet<Transform>();
            PosBones = new HashSet<Transform>();
            NegBones = new HashSet<Transform>();
            
            AllBones = new List<Transform>();
            AllBones.AddRange(smr.bones);
         
            BoneMap = new Dictionary<Transform, int>(); // used to map oldBone Transform to index of newBone in allBones
        }
        
        // Find all bones in sms
        public void GetSectionsBones()
        {
            foreach (var bone in AllBones)
            {
                if (bone != null)
                {
                    CheckForBoneIntersection(bone);
                }
            }
        }

        /// <summary>
        /// Need to figure out if a bone is intersecting the plane
        /// Use the bone hierarchy to determine if a bone should be cut or not.
        /// We should only consider cutting the parent, not the children
        /// If a parent bone resides on opposite side of a child bone, we know to cut. 
        /// </summary>
        /// <param name="bone"></param>
        private void CheckForBoneIntersection(Transform bone)
        {
            sms.Plane.GetSide(bone.position);
            if (bone.parent != null && AllBones.Contains(bone.parent))
            {
                bool parentIsPosSide = sms.Plane.GetSide(bone.parent.position);
                // is child on opposite side of parent?
                if (sms.Plane.GetSide(bone.position) != parentIsPosSide)
                {
                    IntersectingBones.Add(bone.parent);
                }
                else
                {
                    if (parentIsPosSide) PosBones.Add(bone.parent);
                    else NegBones.Add(bone.parent);
                }
            }
            
        }
        
        /// <summary>
        /// Create Copies of all bones
        /// Creates a map for old bones to new bones
        /// </summary>
        public void SeparateBones()
        {
            Debug.Log($"Initial bone count: {AllBones.Count}, bind pose count: {meshData.BindPoses.Count}");
            BoneSliceIndex = AllBones.Count;
            Dictionary<Transform, Transform[]> oldHierarchies = new Dictionary<Transform, Transform[]>();

            foreach (var oldBone in _sliceJob.AllRootBones.ToList())
            {
                // Use for caching (since GetComponentInChildren is expensive)
                if (!oldHierarchies.ContainsKey(oldBone))
                {
                    oldHierarchies[oldBone] = oldBone.gameObject.GetComponentsInChildren<Transform>();
                }

                Transform newBone = Instantiate(oldBone, oldBone.parent, true);
                Transform[] newHierarchy = newBone.gameObject.GetComponentsInChildren<Transform>();
                // Map old bones to new bones and update bind poses
                MapBones(oldHierarchies[oldBone], newHierarchy);
                _sliceJob.AllRootBones.Add(newBone);
            }

            Debug.Log($"Final bone count: {AllBones.Count}, bind pose count: {meshData.BindPoses.Count}");
        }

        public void MapBones(Transform[] oldBones, Transform[] newBones)
        {
            if (oldBones.Length != newBones.Length)
            {
                Debug.LogWarning("MapBones: oldBones.Length != newBones.Length");
                return;
            }
            for (int i = 0; i < oldBones.Length; i++)
            {
                int oldIndex = AllBones.IndexOf(oldBones[i]);
                if (oldIndex < 0 || oldIndex >= meshData.BindPoses.Count)
                {
                    Debug.LogWarning($"Invalid bone index: {oldIndex}");
                    continue;
                }
                int newIndex = AllBones.Count;
                AllBones.Add(newBones[i]);

                meshData.BindPoses.Add(meshData.BindPoses[oldIndex]);

                BoneMap[oldBones[i]] = newIndex;
            }
        }
    } // BoneManager

    void Update()
    {
        if (SliceJobs.All(target => target.IsSlicingComplete))
        {
            foreach (var target in SliceJobs)
            {
                target.Cleanup();
            }
        }
    }
    
    public void PlaneSlicer(Vector3 normal, Vector3 pos)
    {
        Plane = new Plane(normal, pos);
        for (int i = 0; i < SliceJobs.Length; i++)
        {
            SliceJobs[i].SliceTargetByPlane();
        }
    }
}

public class SliceableTriangle
{
    // indices for the triangle
    public readonly int i1;
    public readonly int i2;
    public readonly int i3;
    
    public SliceableTriangle(int i1, int i2, int i3)
    {
        this.i1 = i1;
        this.i2 = i2;
        this.i3 = i3;
    }
    
    private static readonly Dictionary<(bool, bool, bool), Action<int, int, int, MeshData, int>> TriangleCases =
        new Dictionary<(bool, bool, bool), Action<int, int, int, MeshData, int>>
        {
            { (false, true, true), (i1, i2, i3, data, subMesh) => CalculateWithOneNegTriangle(i1, i2, i3, data, subMesh) },
            { (true, false, true), (i1, i2, i3, data, subMesh) => CalculateWithOneNegTriangle(i2, i3, i1, data, subMesh) },
            { (true, true, false), (i1, i2, i3, data, subMesh) => CalculateWithOneNegTriangle(i3, i1, i2, data, subMesh) },
            { (true, false, false), (i1, i2, i3, data, subMesh) => CalculateWithTwoNegTriangle(i1, i2, i3, data, subMesh) },
            { (false, true, false), (i1, i2, i3, data, subMesh) => CalculateWithTwoNegTriangle(i2, i3, i1, data, subMesh) },
            { (false, false, true), (i1, i2, i3, data, subMesh) => CalculateWithTwoNegTriangle(i3, i1, i2, data, subMesh) }
        };

    public void DivideByPlane(MeshData MeshDB, int subMeshIndex, bool _side1, bool _side2, bool _side3)
    {
        if (TriangleCases.TryGetValue((_side1, _side2, _side3), out var action))
        {
            action(i1, i2, i3, MeshDB, subMeshIndex);
        }
        else
        {
            throw new InvalidOperationException("Invalid combination of triangle sides.");
        }
    }
    
    /// <summary>
    /// 
    /// </summary>
    /// <param name="from"></param>
    /// <param name="to"></param>
    /// <param name="MeshDB"></param>
    /// <returns>The index into IntersectionEdges that refers to the current Edge </returns>
    private static int GetOrAddEdge(int from, int to, MeshData MeshDB)
    {
        var edge = new IndexVector(from, to);

        if (!MeshDB.IntersectionEdgesDict.ContainsKey(edge))
        {
            int index = MeshDB.IntersectionEdges.Count;
            MeshDB.IntersectionEdgesDict[edge] = index;
            MeshDB.IntersectionEdges.Add(edge);
        }

        return MeshDB.IntersectionEdgesDict[edge];
    }

    
    /*      pos
  posA\.^^^^^^^^^^^^/posB
       \   .       /
        \      .  /
      -----------.----
      iA  \     /  iB
           \   /
            \ /
            neg
     */
    // The negative will creeate one Negative Triangle and split the pos side into two triangles
    static void CalculateWithOneNegTriangle(int neg, int posA, int posB, MeshData MeshDB, int subMeshIndex)
    {
        int iA = GetOrAddEdge(neg, posA, MeshDB);
        int iB = GetOrAddEdge(neg, posB, MeshDB);

        MeshDB.IntersectingNegTriangles[subMeshIndex].Add(new SectionTriangle(neg, iA, iB, new int[2] { 1, 2 }, new int[1] { 0 }));
        MeshDB.IntersectingPosTriangles[subMeshIndex].Add(new SectionTriangle(posA, iB, iA, new int[2] { 1, 2 }, new int[1] { 0 }));
        MeshDB.IntersectingPosTriangles[subMeshIndex].Add(new SectionTriangle(posA, posB, iB, new int[1] { 2 }, new int[2] { 0, 1 }));

        MeshDB.slicedSectionEdgeIndexes.Add(new IndexVector(iA, iB));
    }

    /*
     *      pos
            / \
           /   \
      iB  /     \  iA
      ---.-----------
        /   .     \
       /       .   \
  negB/____________.\negA
           neg 
     */
    // The negativee will split into two triangles and the pos side will have one triangle
    // Populate IntersectingNegTriangles and InterseectingPosTriangles. Also label which vertices are dynamic (created by cut) or fixed (original)
    static void CalculateWithTwoNegTriangle(int pos, int negA, int negB, MeshData MeshDB, int subMeshIndex)
    {
        // Note: iA and iB are indices to a pair of vertices inside of IntersectingEdges
        // For example, iB above would store the pair of vertices (pos, negB)
        int iA = GetOrAddEdge(negA, pos, MeshDB);
        int iB = GetOrAddEdge(negB, pos, MeshDB);

        MeshDB.IntersectingNegTriangles[subMeshIndex].Add(new SectionTriangle(negA, negB, iB, new int[1] { 2 }, new int[2] { 0, 1 }));
        MeshDB.IntersectingNegTriangles[subMeshIndex].Add(new SectionTriangle(negA, iB, iA, new int[2] { 1, 2 }, new int[1] { 0 }));
        MeshDB.IntersectingPosTriangles[subMeshIndex].Add(new SectionTriangle(pos, iA, iB, new int[2] { 1, 2 }, new int[1] { 0 }));

        MeshDB.slicedSectionEdgeIndexes.Add(new IndexVector(iB, iA));
    }
}

/// <summary>
/// Stores Information about a triangle within the mesh
/// </summary>
public class SectionTriangle
{
    public int[] indexes = new int[3]; // vertex indices via MeeshDB.Vertices
    public int[] dynamicIndexes; // Generated vertices during slice
    public int[] fixedIndexes; // original vertex of mesh not created during slice
    public SectionTriangle(int i1, int i2, int i3, int[] nowDynamicIndexes, int[] nowFixedIndexes)
    {
        indexes[0] = i1;
        indexes[1] = i2;
        indexes[2] = i3;
        dynamicIndexes = nowDynamicIndexes;
        fixedIndexes = nowFixedIndexes;
    }
}
/// <summary>
/// Information about edges formed by two vertices
/// Note that an edge is bidirectional (From, To) and (To, From) refer to the same edge
/// </summary>
public struct IndexVector : IEquatable<IndexVector>
{
    public int From;
    public int To;

    public IndexVector(int from, int to)
    {
        From = from;
        To = to;
    }

    public bool Equals(IndexVector other)
    {
        return (From == other.From && To == other.To) || (From == other.To && To == other.From);
    }

    public override bool Equals(object obj)
    {
        if (obj is IndexVector other)
            return Equals(other);
        return false;
    }
    
    // Deprecated
    public int GetEqualsIndex(List<IndexVector> indexVectors)
    {
        int index = -1;
        for (int i = 0; i < indexVectors.Count; i++)
        {
            if (Equals(indexVectors[i]))
            {
                index = i;
                break;
            }
        }                
        return index;
    }

    public override int GetHashCode()
    {
        return From.GetHashCode() ^ To.GetHashCode();
    }

    public override string ToString()
    {
        return $"({From} -> {To})";
    }
}