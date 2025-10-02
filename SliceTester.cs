using System.Collections.Generic;
using UnityEngine;

public class SliceTester : MonoBehaviour
{
    public bool isDebug = false;
    [SerializeField] private SkeletonMeshSlicer sms;
    [SerializeField] private Transform rootBone;
    Animator animator;
    
    private bool triggered = false;
    
    Subscription<ArenaCollapseEvent> arena_collapse_subscription;
    Subscription<EnteringArenaEvent> arena_entering_subscription;
 
    void Start()
    {
        arena_collapse_subscription = EventBus.Subscribe<ArenaCollapseEvent>(TrySlice);
        arena_entering_subscription = EventBus.Subscribe<EnteringArenaEvent>(AssignNextEnemy);
    }
    
    private void OnDestroy()
    {
        EventBus.Unsubscribe(arena_entering_subscription);
        EventBus.Unsubscribe(arena_collapse_subscription);
    }

    void Update()
    {
        if (Input.GetMouseButtonDown(0) && isDebug)
        {
            if (sms != null && !triggered)
            {
                Debug.Log("TRYING SLICE");
                sms.SliceByMeshPlane(transform.up, transform.position, () => ActiveRagdollWhenNeeded(transform.up, transform.position));
            }
        }
    }
    [Header("Plane Settings")]
    public GameObject slicingPlanePrefab; // Assign the debug prefab
    public float planeSize = 5f;
    public float planeThickness = 1f;
    public bool showDebugPlane = true;

    public void TrySlice(ArenaCollapseEvent e)
    {
        if (e.defeated_enemy != sms.gameObject) { return; }
        if (!e.defeated_enemy.TryGetComponent<SkeletonMeshSlicer>(out var slicer))
        {
            Debug.LogWarning("Enemy does not have a slicer component"); 
            return; 
        }
        Vector3 planeNormal = transform.forward;
        Vector3 planePosition = rootBone?.position ?? sms.transform.position;
        
        GameObject currentPlane = Instantiate(slicingPlanePrefab, planePosition, Quaternion.LookRotation(planeNormal)); 
        
        currentPlane.transform.localScale = new Vector3(planeSize, planeSize, planeThickness);
        var renderer = currentPlane.GetComponent<Renderer>();
        if (renderer != null)
        {
            renderer.enabled = showDebugPlane;
            if (showDebugPlane)
            {
                renderer.material.color = new Color(1, 0, 0, 0.3f);
            }
        }

        SliceUsingPlaneTransform(currentPlane.transform);

        Destroy(currentPlane, showDebugPlane ? 10f : 0.1f);
    }

    public void AssignNextEnemy(EnteringArenaEvent e)
    {
        sms = e.enemyObject.GetComponent<SkeletonMeshSlicer>();
        if (sms == null)
        {
            Debug.LogError("Could not find SkeletonMeshSlicer on enemy!");
            return;
        }

        animator = sms.GetComponent<Animator>();
    
        rootBone = FindChestBone(sms.transform);
    
        if (rootBone == null)
        {
            Debug.LogWarning($"No bone tagged 'Chest' found in {sms.name}, using transform position");
            rootBone = sms.transform;
        }
    }

    private Transform FindChestBone(Transform transform)
    {
        foreach (Transform child in transform.GetComponentsInChildren<Transform>())
        {
            if (child.CompareTag("Chest")) 
                return child;
        }
        return null;
    }
    
    void SliceUsingPlaneTransform(Transform planeTransform)
    {
        Vector3 planeNormal = planeTransform.forward;
        Vector3 planePosition = planeTransform.position;
        sms.SliceByMeshPlane(planeNormal, planePosition, () => ActiveRagdollWhenNeeded(planeNormal, planePosition));
    }

    // Only used for manually placing a plane with a trigger on it
    void OnTriggerEnter(Collider other)
    {
        var slicer = other.gameObject.GetComponent<SkeletonMeshSlicer>();
        if (slicer != null)
        {
            Debug.Log(other.gameObject.name);
            sms = slicer;
        } 
    }

    /*void ActiveRagdollWhenNeeded()
    {
        var brokenBones = new List<Transform>();
        var separatedBones = new List<Transform>();
        foreach (var sliceTarget in sms.sliceTargets)
        {
            brokenBones.AddRange(sliceTarget.sectionsBones);
            separatedBones.AddRange(sliceTarget.allRootBones);
        }
        
        // Active ragdoll of original root bone when one bone with tag of leg gets cut
        foreach (var bone in brokenBones)
        {
            {
                ActiveRagdollInHierarchy(rootBone);
                animator.enabled = false;
                break;
            }
        }

        foreach (var bone in separatedBones)
        {
            if (bone != rootBone)
                ActiveRagdollInHierarchy(bone);
        }
    }

    */
    [Header("Slice Force Settings")]
    public float sliceForce = 15f;
    public float upwardForce = 5f; 
    public float sliceTorque = 5f;
    public float forceRandomness = 1f;

    void ActiveRagdollWhenNeeded(Vector3 sliceNormal, Vector3 slicePosition)
    {
        var brokenBones = new List<Transform>();
        var separatedBones = new List<Transform>();

        foreach (var sliceTarget in sms.sliceTargets)
        {
            brokenBones.AddRange(sliceTarget.sectionsBones);
            separatedBones.AddRange(sliceTarget.allRootBones);
        }

        // Clean up spine bone if it exists
        GameObject go = GameObject.Find("SlicedObjectParent");
        foreach (Transform bone in go.transform)
        {
            if (bone.name == "DEF-spine.002")
            {
                Destroy(bone.gameObject);
            }
        }

        // Activate ragdoll on main body
        foreach (var bone in brokenBones)
        {
            ActiveRagdollInHierarchy(rootBone);
            animator.enabled = false;
            break;
        }

        // Apply forces to separated parts
        foreach (var bone in separatedBones)
        {
            if (bone != rootBone)
            {
                ActiveRagdollInHierarchy(bone);
                Rigidbody rb = bone.GetComponent<Rigidbody>();
                if (rb != null)
                {
                    Vector3 forceDirection = (bone.position - slicePosition).normalized;
                    forceDirection.y += 0.3f; // Add some upward bias
                    forceDirection = forceDirection.normalized;
                
                    // Add randomness
                    forceDirection += new Vector3(
                        Random.Range(-forceRandomness, forceRandomness),
                        Random.Range(-forceRandomness/2, forceRandomness),
                        Random.Range(-forceRandomness, forceRandomness)
                    );
                
                    // Apply forces
                    rb.AddForce(forceDirection * sliceForce, ForceMode.Impulse);
                    rb.AddForce(Vector3.up * upwardForce, ForceMode.Impulse); // Additional upward force
                
                    // More dramatic torque
                    Vector3 randomTorque = new Vector3(
                        Random.Range(-2f, 2f),
                        Random.Range(-2f, 2f),
                        Random.Range(-2f, 2f)
                    ) * sliceTorque;
                    rb.AddTorque(randomTorque, ForceMode.Impulse);
                
                    // Debug visualization
                    Debug.DrawRay(bone.position, forceDirection * 3f, Color.red, 2f);
                    Debug.Log($"Applied force to {bone.name}: {forceDirection * sliceForce}");
                }
            }
        }
    }
    
    void ActiveRagdollInHierarchy(Transform newRootBone)
    {
        var rgBodys = newRootBone.GetComponentsInChildren<Rigidbody>();
        foreach (var rg in rgBodys)
            rg.isKinematic = false;
        var colBodys = newRootBone.GetComponentsInChildren<Collider>();
        foreach (var col in colBodys)
            col.isTrigger = false;
    }
}