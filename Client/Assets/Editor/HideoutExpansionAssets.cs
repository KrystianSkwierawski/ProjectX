using System;
using System.Linq;
using Assets.Scripts.Areas.Hideout;
using Assets.Scripts.Areas.Inventory.Mono;
using Assets.Scripts.Areas.Shared.Mono;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

namespace ProjectX.Editor
{
    public static class HideoutExpansionAssets
    {
        private const string Room = "Assets/Prefabs/Locations/Resources/HideoutEnvironmentPrefab.prefab";
        private const string Farm = "Assets/Prefabs/Locations/Farm.prefab";
        private const string Gathering = "Assets/Prefabs/Professions/Gathering/";
        private const string Spawning = "Assets/Prefabs/Spawning/";
        private const string Navigation = "Assets/Resources/HideoutNavMesh.asset";

        [MenuItem("ProjectX/Author Hideout Expansion")]
        public static void Create()
        {
            var treeNames = new[] { "Oak", "Birch", "Pine" };
            var colors = new[] { new Color(0.45f, 0.7f, 0.3f), new Color(0.75f, 0.85f, 0.4f), new Color(0.22f, 0.48f, 0.3f) };

            for (var i = 0; i < treeNames.Length; i++)
            {
                CreateTree(treeNames[i], colors[i]);
            }

            var room = PrefabUtility.LoadPrefabContents(Room);
            var existing = room.GetComponentsInChildren<HideoutBuilding>(true);

            foreach (var old in existing
                .Where(x => (int)x.BuildingId != 1))
            {
                UnityEngine.Object.DestroyImmediate(old.gameObject);
            }

            var names = new[] { "Alchemy", "Blacksmithing", "Cooking", "Forestry", "FishingPond", "PurpleMine", "WhiteMine", "CopperMine", "BlackMine", "Stash" };

            for (var i = 0; i < names.Length; i++)
            {
                CreateSite(room.transform, names[i], i + 2);
            }

            ApplySiteLayout(room);
            SaveRoom(room);
            PrefabUtility.UnloadPrefabContents(room);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Room), scene);
            EditorSceneManager.SaveScene(scene, "Assets/Scenes/HideoutScene.unity");
            AddMerchantSeeds();
            AssetDatabase.SaveAssets();
            Validate();
            RenderOverview();
        }

        private static void ApplySiteLayout(GameObject room)
        {
            // Indexed by building ID, starting with Farm.
            var positions = new[]
            {
                new Vector3(-8.8f, 0, -6.7f),
                new Vector3(-4.3f, 0, -5.5f),
                new Vector3(4, 0, -5.5f),
                new Vector3(8.7f, 0, -5.5f),
                new Vector3(-8.8f, 0, 1),
                new Vector3(-3.3f, 0, 1),
                new Vector3(2.1f, 0, 0),
                new Vector3(7.8f, 0, 0),
                new Vector3(2.1f, 0, 6.5f),
                new Vector3(7.8f, 0, 6.5f),
                new Vector3(-8.8f, 0, 7.5f)
            };

            foreach (var building in room.GetComponentsInChildren<HideoutBuilding>(true))
            {
                var id = (int)building.BuildingId;
                var isMine = id >= 7 && id <= 10;
                var site = building.transform;
                var content = site.Find("Content");
                var floor = content.Find("Floor");
                var station = site.Find("BuildStation");
                var width = id == 5 || isMine ? 3.6f : 3.4f;
                var depth = isMine ? 3.8f : width;

                site.localPosition = positions[id - 1];
                floor.localScale = new Vector3(width, floor.localScale.y, depth);
                station.localScale = new Vector3(width, station.localScale.y, depth);

                if (building.BuildingId == HideoutBuildingEnum.Blacksmithing)
                {
                    var anvil = content.Find("BlacksmithingCrafting");
                    var anvilPrefab = PrefabUtility.GetCorrespondingObjectFromSource(anvil);
                    anvil.localRotation = anvilPrefab.localRotation;
                    anvil.localPosition = new Vector3(0, floor.localPosition.y + floor.localScale.y * 0.5f, 0);
                }

                var slots = new SerializedObject(building).FindProperty("_slots");

                if (slots.arraySize == 0)
                {
                    continue;
                }

                var spacing = id == 5 ? new Vector2(2.05f, 1.7f) : isMine ? new Vector2(1.45f, 1.15f) : new Vector2(1.4f, 1.05f);
                var height = isMine ? GetMineSpawnHeight(building, floor) : 0.065f;

                for (var i = 0; i < slots.arraySize; i++)
                {
                    var slot = (Spawner)slots.GetArrayElementAtIndex(i).objectReferenceValue;
                    slot.transform.localPosition = new Vector3((i % 2 - 0.5f) * spacing.x, height, (i / 2 - 1) * spacing.y);
                }
            }
        }

        private static float GetMineSpawnHeight(HideoutBuilding building, Transform floor)
        {
            var crop = new SerializedObject(building).FindProperty("_crops").GetArrayElementAtIndex(0);
            var spawner = (Spawner)crop.FindPropertyRelative("Spawner").objectReferenceValue;
            var rock = UnityEngine.Object.Instantiate(spawner.Prefab, Vector3.zero, spawner.Prefab.transform.rotation, building.transform);

            try
            {
                var lowest = rock.GetComponentsInChildren<Renderer>()
                    .Min(renderer => renderer.bounds.min.y);
                var floorTop = floor.localPosition.y + floor.localScale.y * 0.5f;

                return floorTop - lowest;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(rock);
            }
        }

        private static void SaveRoom(GameObject room)
        {
            var surface = room.GetComponent<NavMeshSurface>();
            surface.BuildNavMesh();

            var data = AssetDatabase.LoadAssetAtPath<NavMeshData>(Navigation);
            EditorUtility.CopySerialized(surface.navMeshData, data);
            surface.navMeshData = data;
            EditorUtility.SetDirty(data);
            PrefabUtility.SaveAsPrefabAsset(room, Room);
        }

        private static void CreateTree(string name, Color color)
        {
            var path = Gathering + name + "Tree.prefab";
            if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null)
            {
                AssetDatabase.CopyAsset(Gathering + "Tree.prefab", path);
            }

            var materialPath = "Assets/Materials/Hideout" + name + "Tree.mat";
            if (AssetDatabase.LoadAssetAtPath<Material>(materialPath) == null)
            {
                AssetDatabase.CopyAsset("Assets/Resources/Materials/TreeBark_BaseColor.mat", materialPath);
            }

            var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            EditorUtility.CopySerialized(AssetDatabase.LoadAssetAtPath<Material>("Assets/Resources/Materials/TreeBark_BaseColor.mat"), material);
            material.name = "Hideout" + name + "Tree";
            material.SetColor("_BaseColor", color);
            EditorUtility.SetDirty(material);
            var tree = PrefabUtility.LoadPrefabContents(path);
            tree.name = name + "Tree";
            tree.transform.localScale = Vector3.one * 0.45f;
            foreach (var renderer in tree.GetComponentsInChildren<Renderer>(true))
            {
                renderer.sharedMaterial = material;
            }

            PrefabUtility.SaveAsPrefabAsset(tree, path);
            PrefabUtility.UnloadPrefabContents(tree);
            var networkObject = AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponent<Unity.Netcode.NetworkObject>();
            typeof(Unity.Netcode.NetworkObject).GetMethod("OnValidate", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .Invoke(networkObject, null);
            EditorUtility.SetDirty(networkObject);
            AssetDatabase.SaveAssets();
            CreateSpawner(name + "Tree", AssetDatabase.LoadAssetAtPath<GameObject>(path));
            var registry = new SerializedObject(AssetDatabase.LoadMainAssetAtPath("Assets/DefaultNetworkPrefabs.asset"));
            var list = registry.FindProperty("List");
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);

            if (!Enumerable.Range(0, list.arraySize)
                .Any(i => list.GetArrayElementAtIndex(i).FindPropertyRelative("Prefab").objectReferenceValue == prefab))
            {
                list.InsertArrayElementAtIndex(list.arraySize);
                var entry = list.GetArrayElementAtIndex(list.arraySize - 1);
                entry.FindPropertyRelative("Override").intValue = 0;
                entry.FindPropertyRelative("Prefab").objectReferenceValue = prefab;
                entry.FindPropertyRelative("SourcePrefabToOverride").objectReferenceValue = null;
                entry.FindPropertyRelative("SourceHashToOverride").longValue = 0;
                entry.FindPropertyRelative("OverridingTargetPrefab").objectReferenceValue = null;
                registry.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private static Spawner CreateSpawner(string name, GameObject prefab)
        {
            var path = Spawning + "Hideout" + name + "Spawner.prefab";
            var obj = new GameObject(name + "Spawner");
            obj.AddComponent<BoxCollider>().enabled = false;
            var spawner = obj.AddComponent<Spawner>();
            var serialized = new SerializedObject(spawner);
            serialized.FindProperty("_prefab").objectReferenceValue = prefab;
            serialized.FindProperty("_count").intValue = 1;
            serialized.FindProperty("_maintainPopulation").boolValue = false;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(obj, path);
            UnityEngine.Object.DestroyImmediate(obj);
            return AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponent<Spawner>();
        }

        private static void CreateSite(Transform room, string name, int id)
        {
            var site = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Farm));
            PrefabUtility.UnpackPrefabInstance(site, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            site.name = name;
            site.transform.SetParent(room, false);
            var content = site.transform.Find("Content");
            var building = site.GetComponent<HideoutBuilding>();

            var serialized = new SerializedObject(building);
            serialized.FindProperty("_buildingId").intValue = id;
            var crops = serialized.FindProperty("_crops");
            crops.arraySize = id == 5 ? 3 : id >= 7 && id <= 10 ? 1 : 0;

            if (id == 5)
            {
                var names = new[] { "Oak", "Birch", "Pine" };
                for (var i = 0; i < names.Length; i++)
                {
                    SetCrop(crops.GetArrayElementAtIndex(i), 402 + 2 * i, 401 + 2 * i, AssetDatabase.LoadAssetAtPath<GameObject>(Spawning + "Hideout" + names[i] + "TreeSpawner.prefab").GetComponent<Spawner>());
                }
            }
            else if (id >= 7 && id <= 10)
            {
                var rock = AssetDatabase.LoadAssetAtPath<GameObject>(Gathering + name.Replace("Mine", "Rock") + ".prefab");
                SetCrop(crops.GetArrayElementAtIndex(0), 0, 300 + id - 7, CreateSpawner(name, rock));
            }
            else
            {
                foreach (var slot in content.GetComponentsInChildren<Spawner>(true))
                {
                    UnityEngine.Object.DestroyImmediate(slot.gameObject);
                }

                serialized.FindProperty("_slots").arraySize = 0;
                if (id >= 2 && id <= 4)
                {
                    var station = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Professions/Crafting/" + name + "Crafting.prefab"));
                    station.name = name + "Crafting";
                    station.transform.SetParent(content, false);
                    station.transform.localPosition = Vector3.zero;
                    station.transform.localRotation = Quaternion.identity;
                }
                else if (id == 6)
                {
                    var water = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    water.name = "Water";
                    water.tag = "Water";
                    water.transform.SetParent(content, false);
                    water.transform.localPosition = new Vector3(0, 0.08f, 0);
                    water.transform.localScale = new Vector3(3, 0.1f, 3);
                    var waterPath = "Assets/Materials/HideoutPondWater.mat";
                    if (AssetDatabase.LoadAssetAtPath<Material>(waterPath) == null)
                    {
                        AssetDatabase.CopyAsset("Assets/Materials/FarmFloor.mat", waterPath);
                    }

                    var waterMaterial = AssetDatabase.LoadAssetAtPath<Material>(waterPath);
                    waterMaterial.SetColor("_BaseColor", new Color(0.13f, 0.48f, 0.62f));
                    waterMaterial.SetColor("_Color", new Color(0.13f, 0.48f, 0.62f));
                    EditorUtility.SetDirty(waterMaterial);
                    water.GetComponent<Renderer>().sharedMaterial = waterMaterial;
                    var rim = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    rim.name = "PondRim";
                    rim.transform.SetParent(content, false);
                    rim.transform.localPosition = new Vector3(0, 0.035f, 0);
                    rim.transform.localScale = new Vector3(3.5f, 0.06f, 3.5f);
                    rim.GetComponent<Renderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/DungeonGrey.mat");
                }
                else if (id == 11)
                {
                    var chest = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    chest.name = "Stash";
                    chest.transform.SetParent(content, false);
                    chest.transform.localPosition = new Vector3(0, 0.55f, 0);
                    chest.transform.localScale = new Vector3(1.8498f, 0.646567f, 0.78096f);
                    var rodPath = AssetDatabase.GUIDToAssetPath("675edc7108966a04e9b5a6fd1ee38676");
                    var oldMaterial = AssetDatabase.LoadAllAssetsAtPath(rodPath).OfType<Material>()
                        .Where(x => AssetDatabase.TryGetGUIDAndLocalFileIdentifier(x, out string guid, out long localId) && localId == -6478536213147159724L)
                        .FirstOrDefault();
                    chest.GetComponent<Renderer>().sharedMaterial = oldMaterial;
                    chest.AddComponent<StashStation>();
                }
            }

            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetCrop(SerializedProperty property, int seed, int product, Spawner spawner)
        {
            property.FindPropertyRelative("Seed").intValue = seed;
            property.FindPropertyRelative("Product").intValue = product;
            property.FindPropertyRelative("Spawner").objectReferenceValue = spawner;
        }

        private static void AddMerchantSeeds()
        {
            var scene = EditorSceneManager.OpenScene("Assets/Scenes/EnvironmentScene.unity", OpenSceneMode.Single);
            var oldStashes = scene.GetRootGameObjects()
                .SelectMany(x => x.GetComponentsInChildren<StashStation>(true))
                .ToArray();

            foreach (var oldStash in oldStashes)
            {
                UnityEngine.Object.DestroyImmediate(oldStash.gameObject);
            }

            var merchant = scene.GetRootGameObjects()
                .SelectMany(x => x.GetComponentsInChildren<MerchantNpc>(true))
                .First();

            var serialized = new SerializedObject(merchant);
            var items = serialized.FindProperty("_items");
            foreach (var seed in new[] { 402, 404, 406 })
            {
                if (Enumerable.Range(0, items.arraySize)
                    .Any(i => items.GetArrayElementAtIndex(i).FindPropertyRelative("_type").intValue == seed))
                {
                    continue;
                }

                items.InsertArrayElementAtIndex(items.arraySize);
                var item = items.GetArrayElementAtIndex(items.arraySize - 1);
                item.FindPropertyRelative("_type").intValue = seed;
                item.FindPropertyRelative("_count").intValue = 1;
            }

            serialized.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.SaveScene(scene);
        }

        public static void RenderOverview()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var root = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Room));
            var cameraObject = new GameObject("HideoutOverviewCamera");
            var lightObject = new GameObject("HideoutOverviewLight");
            var target = new RenderTexture(1200, 1200, 24);
            var image = new Texture2D(1200, 1200, TextureFormat.RGB24, false);

            try
            {
                foreach (var building in root.GetComponentsInChildren<HideoutBuilding>(true))
                {
                    building.transform.Find("Content").gameObject.SetActive(true);
                    building.transform.Find("BuildStation").gameObject.SetActive(false);
                }

                var forestry = root.GetComponentsInChildren<HideoutBuilding>(true)
                    .Where(x => (int)x.BuildingId == 5)
                    .Single();
                var slots = forestry.GetComponentsInChildren<Spawner>(true);
                var names = new[] { "Oak", "Birch", "Pine" };

                for (var i = 0; i < slots.Length; i++)
                {
                    var tree = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Gathering + names[i % 3] + "Tree.prefab"));
                    tree.transform.position = slots[i].transform.position;
                    tree.transform.SetParent(root.transform, true);
                    Debug.Log("Overview tree " + tree.name + " bounds: " + tree.GetComponentInChildren<Renderer>().bounds);
                }

                var camera = cameraObject.AddComponent<Camera>();
                cameraObject.transform.position = new Vector3(0, 30, -1);
                cameraObject.transform.rotation = Quaternion.Euler(90, 0, 0);
                camera.orthographic = true;
                camera.orthographicSize = 13;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0.12f, 0.12f, 0.12f);
                camera.targetTexture = target;
                var light = lightObject.AddComponent<Light>();
                light.type = LightType.Directional;
                lightObject.transform.rotation = Quaternion.Euler(45, -30, 0);
                camera.Render();
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, 1200, 1200), 0, 0);
                image.Apply();
                System.IO.Directory.CreateDirectory("Logs");
                System.IO.File.WriteAllBytes("Logs/hideout-overview.png", image.EncodeToPNG());
                Debug.Log("Hideout overview rendered to Logs/hideout-overview.png.");
            }
            finally
            {
                RenderTexture.active = null;
                UnityEngine.Object.DestroyImmediate(root);
                UnityEngine.Object.DestroyImmediate(cameraObject);
                UnityEngine.Object.DestroyImmediate(lightObject);
                UnityEngine.Object.DestroyImmediate(target);
                UnityEngine.Object.DestroyImmediate(image);
            }
        }
        private static void ValidatePresentation(GameObject room)
        {
            var preview = UnityEngine.Object.Instantiate(room);
            try
            {
                var now = DateTimeOffset.UtcNow;
                foreach (var view in preview.GetComponentsInChildren<HideoutBuilding>(true))
                {
                    typeof(HideoutBuilding).GetMethod("Awake", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                        .Invoke(view, null);
                    var definition = new HideoutBuildingDto { Id = view.BuildingId };
                    view.Apply(definition, now, false);
                    var content = view.transform.Find("Content").gameObject;
                    var station = view.transform.Find("BuildStation").gameObject;
                    var countdown = view.transform.Find("Countdown").gameObject;

                    if (!station.activeSelf || content.activeSelf || countdown.activeSelf)
                    {
                        throw new InvalidOperationException("Unbuilt presentation failed for " + view.name);
                    }

                    definition.BuildEndsAt = now.AddSeconds(20);
                    view.Apply(definition, now, false);
                    if (station.activeSelf || !content.activeSelf || !countdown.activeSelf)
                    {
                        throw new InvalidOperationException("Construction presentation failed for " + view.name);
                    }

                    definition.BuildEndsAt = now.AddSeconds(-1);
                    view.Apply(definition, now, false);
                    if (!content.activeSelf || countdown.activeSelf || station.activeSelf != (view.BuildingId == HideoutBuildingEnum.Stash))
                    {
                        throw new InvalidOperationException("Completed presentation failed for " + view.name);
                    }
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(preview);
            }
        }
        public static void Validate()
        {
            var room = AssetDatabase.LoadAssetAtPath<GameObject>(Room);
            room.GetComponent<LocationEnvironment>().ValidateNavigation();
            var buildings = room.GetComponentsInChildren<HideoutBuilding>(true);
            if (buildings.Length != 11 || Enumerable.Range(1, 11)
                .Any(id => buildings.Count(x => (int)x.BuildingId == id) != 1))
            {
                throw new InvalidOperationException("Hideout must have one site for each building.");
            }

            foreach (var building in buildings
                .Where(x => (int)x.BuildingId == 1 || (int)x.BuildingId == 5 || (int)x.BuildingId >= 7 && (int)x.BuildingId <= 10))
            {
                if (building.GetComponentsInChildren<Spawner>(true).Length != 6)
                {
                    throw new InvalidOperationException(building.name + " requires six slots.");
                }
            }

            var portal = room.GetComponentsInChildren<DungeonPortal>(true)
                .Where(x => x.Destination == LocationEnum.EnvironmentScene)
                .Single();

            if (buildings.Any(x => Vector3.Distance(x.transform.position, portal.transform.position) < 4))
            {
                throw new InvalidOperationException("A building overlaps the return portal.");
            }

            var treePrefabs = new[] { "Oak", "Birch", "Pine" }
                .Select(x => AssetDatabase.LoadAssetAtPath<GameObject>(Gathering + x + "Tree.prefab"))
                .ToArray();
            var hashes = treePrefabs
                .Concat(new[] { AssetDatabase.LoadAssetAtPath<GameObject>(Gathering + "Tree.prefab") })
                .Select(x => new SerializedObject(x.GetComponent<Unity.Netcode.NetworkObject>()).FindProperty("GlobalObjectIdHash").longValue)
                .ToArray();
            if (hashes.Any(x => x == 0) || hashes.Distinct().Count() != hashes.Length)
            {
                throw new InvalidOperationException("Tree network prefab hashes must be nonzero and unique.");
            }

            Debug.Log("Hideout tree mesh bounds: " + treePrefabs[0].GetComponentInChildren<MeshFilter>().sharedMesh.bounds);
            var meshes = treePrefabs
                .Select(x => x.GetComponentInChildren<MeshFilter>().sharedMesh)
                .Distinct()
                .Count();

            var materials = treePrefabs
                .Select(x => x.GetComponentInChildren<Renderer>().sharedMaterial)
                .Distinct()
                .Count();

            if (meshes != 1 || materials != 3 || treePrefabs.Any(x => !x.CompareTag("Tree")))
            {
                throw new InvalidOperationException("Tree variants must share their mesh and use distinct materials and the Tree tag.");
            }

            var registry = new SerializedObject(AssetDatabase.LoadMainAssetAtPath("Assets/DefaultNetworkPrefabs.asset"));
            var registrations = registry.FindProperty("List");

            foreach (var tree in treePrefabs)
            {
                if (Enumerable.Range(0, registrations.arraySize)
                    .Count(i => registrations.GetArrayElementAtIndex(i).FindPropertyRelative("Prefab").objectReferenceValue == tree) != 1)
                {
                    throw new InvalidOperationException(tree.name + " must be registered exactly once as a network prefab.");
                }

                var instance = UnityEngine.Object.Instantiate(tree);
                var bounds = instance.GetComponentInChildren<Renderer>().bounds;
                var collider = instance.GetComponent<Collider>();
                var colliderEnabled = collider != null && collider.enabled;

                UnityEngine.Object.DestroyImmediate(instance);

                if (bounds.size.y < 4 || bounds.size.x < 1.5f || !colliderEnabled)
                {
                    throw new InvalidOperationException(tree.name + " has unexpected visible bounds or no enabled collider: " + bounds);
                }
            }

            foreach (var building in buildings
                .Where(x => (int)x.BuildingId == 5 || (int)x.BuildingId >= 7 && (int)x.BuildingId <= 10))
            {
                if (building.GetComponentsInChildren<Spawner>(true).Any(x => Vector3.Distance(x.transform.position, building.transform.position) > 4))
                {
                    throw new InvalidOperationException(building.name + " has a slot outside the management range.");
                }
            }

            var nav = NavMesh.AddNavMeshData(AssetDatabase.LoadAssetAtPath<NavMeshData>("Assets/Resources/HideoutNavMesh.asset"));
            try
            {
                if (!NavMesh.SamplePosition(new Vector3(0, 0, -8), out var start, 3, NavMesh.AllAreas))
                {
                    throw new InvalidOperationException("Hideout entrance is not reachable on the navigation mesh.");
                }

                foreach (var building in buildings)
                {
                    var offsets = new[] { Vector3.forward, Vector3.back, Vector3.left, Vector3.right };
                    var reachable = false;

                    foreach (var offset in offsets)
                    {
                        var path = new NavMeshPath();
                        var approach = building.transform.position + offset * 2.4f;

                        if (NavMesh.SamplePosition(approach, out var destination, 0.7f, NavMesh.AllAreas)
                            && NavMesh.CalculatePath(start.position, destination.position, NavMesh.AllAreas, path)
                            && path.status == NavMeshPathStatus.PathComplete)
                        {
                            reachable = true;
                            break;
                        }
                    }

                    if (!reachable)
                    {
                        throw new InvalidOperationException("No navigation path to " + building.name);
                    }
                }
            }
            finally
            {
                nav.Remove();
            }
            ValidatePresentation(room);
            Debug.Log("Hideout expansion site and navigation validation passed.");
        }
    }
}
