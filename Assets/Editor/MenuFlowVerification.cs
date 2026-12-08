using System;
using System.IO;
using GravityRoguelike.Run;
using GravityRoguelike.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Tilemaps;
using Object = UnityEngine.Object;

// Executed in a separate Unity batch process. Exercises the real scene and generated run.
public static class MenuFlowVerification
{
    public static void Run()
    {
        AssetDatabase.Refresh();
        foreach (string name in new[] { "Start", "Main", "Shop" })
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath("Assets/Resources/MenuBackgrounds/" + name + ".png");
            importer.mipmapEnabled = false;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.filterMode = FilterMode.Point;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
        }
        EditorSceneManager.OpenScene("Assets/Scenes/MainMenuDemo.unity");
        SessionState.SetBool("Menu.Verify", true);
        SessionState.SetInt("Menu.Stage", 0);
        SessionState.SetFloat("Menu.Timeout", (float)EditorApplication.timeSinceStartup + 300);
        EditorApplication.EnterPlaymode();
    }

    [InitializeOnLoadMethod]
    private static void Resume()
    {
        if (SessionState.GetBool("Menu.Verify", false)) EditorApplication.update += Tick;
    }

    private static int checkedFrame = -1;
    private static PlayerController2D savedPlayer;
    private static Vector3 savedPosition;
    private static int savedTiles;
    private static int Tiles()
    {
        int count = 0;
        foreach (var map in Object.FindObjectsByType<Tilemap>(FindObjectsSortMode.None)) count += map.GetUsedTilesCount();
        return count;
    }
    private static void Check(bool value, string message)
    {
        if (!value) throw new Exception(message);
        Debug.Log("MENU CHECK: " + message);
    }
    private static void Tick()
    {
        if (!EditorApplication.isPlaying || EditorApplication.isCompiling || checkedFrame == Time.frameCount) return;
        checkedFrame = Time.frameCount;
        try
        {
            if (EditorApplication.timeSinceStartup > SessionState.GetFloat("Menu.Timeout", 0)) throw new TimeoutException("Menu verification timed out");
            var menu = Object.FindAnyObjectByType<FrontEndMenu>();
            var flow = Object.FindAnyObjectByType<RunFlowController>();
            if (menu == null || flow == null) return;
            int stage = SessionState.GetInt("Menu.Stage", 0);
            switch (stage)
            {
                case 0:
                    Check(menu.CurrentScreen == FrontEndMenu.Screen.Start, "Starts on title screen");
                    Check(flow.Player == null, "No player before Play");
                    foreach (string name in new[] { "Start", "Main", "Shop" }) Check(Resources.Load<Texture2D>("MenuBackgrounds/" + name) != null, "Background loaded: " + name);
                    menu.Show(FrontEndMenu.Screen.Main);
                    break;
                case 1:
                    Check(menu.CurrentScreen == FrontEndMenu.Screen.Main, "Title leads to main menu");
                    menu.Show(FrontEndMenu.Screen.Shop);
                    break;
                case 2:
                    Check(menu.CurrentScreen == FrontEndMenu.Screen.Shop && flow.Player == null, "Shop accessible before a run");
                    menu.Show(FrontEndMenu.Screen.Main);
                    menu.Play();
                    break;
                case 3:
                    if (flow.CurrentState != RunFlowController.RunState.SelectingClass) return;
                    Check(!menu.IsOpen, "Play reveals character selection");
                    var card = Object.FindAnyObjectByType<CharacterSelectCard>();
                    Check(card != null, "Character selection cards available");
                    card.OnPointerClick(new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left });
                    break;
                case 4:
                    if (flow.CurrentState != RunFlowController.RunState.Playing) return;
                    if (Time.timeScale <= 0) return;
                    Check(EventSystem.current != null && EventSystem.current.isActiveAndEnabled,
                        "Shared EventSystem survives hiding character selection");
                    savedPlayer = flow.Player;
                    savedPosition = savedPlayer.transform.position;
                    savedTiles = Tiles();
                    Check(menu.TryPause(), "Playing can be paused");
                    Check(Time.timeScale == 0, "Pause freezes time");
                    var input = EventSystem.current.GetComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
                    Check(input != null && input.isActiveAndEnabled && input.point.action.enabled && input.leftClick.action.enabled,
                        "Pointer and click actions remain enabled during pause");
                    break;
                case 5:
                    Check(savedPlayer.transform.position == savedPosition, "Player stays still while paused");
                    Check(menu.CurrentScreen == FrontEndMenu.Screen.Pause, "Pause overlay visible");
                    Check(Object.FindObjectsByType<EventSystem>(FindObjectsInactive.Include).Length == 1,
                        "Only one EventSystem exists, including hidden UI");
                    Canvas.ForceUpdateCanvases();
                    var back = Array.Find(menu.GetComponentsInChildren<UnityEngine.UI.Button>(), b => b.name == "Zum Hauptmenü");
                    Check(back != null, "Pause back button exists");
                    var position = RectTransformUtility.WorldToScreenPoint(null, back.transform.position);
                    var mouse = Mouse.current ?? InputSystem.AddDevice<Mouse>();
                    InputSystem.QueueStateEvent(mouse, new UnityEngine.InputSystem.LowLevel.MouseState { position = position }.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Left));
                    break;
                case 6:
                    InputSystem.QueueStateEvent(Mouse.current, new UnityEngine.InputSystem.LowLevel.MouseState { position = Mouse.current.position.ReadValue() });
                    break;
                case 7:
                    Check(menu.CurrentScreen == FrontEndMenu.Screen.Main, "Real mouse click opens main menu while paused");
                    menu.Show(FrontEndMenu.Screen.Main);
                    break;
                case 8:
                    Check(Time.timeScale == 0 && flow.Player == savedPlayer, "Main menu preserves paused run");
                    menu.Show(FrontEndMenu.Screen.Shop);
                    break;
                case 9:
                    Check(Time.timeScale == 0, "Shop keeps existing run paused");
                    menu.Show(FrontEndMenu.Screen.Main);
                    menu.Play();
                    break;
                case 10:
                    if (menu.IsOpen) return;
                    Check(Time.timeScale == 1, "Resume restores time");
                    Check(flow.Player == savedPlayer && Tiles() == savedTiles, "Resume preserves player and map");
                    Time.timeScale = 0;
                    Check(!menu.TryPause(), "Existing modal pause is not stolen");
                    Time.timeScale = 1;
                    Check(menu.TryPause(), "Pause can be opened repeatedly");
                    Object.Destroy(menu);
                    break;
                case 11:
                    Check(Time.timeScale == 1, "Destroying menu releases pause");
                    SessionState.SetBool("Menu.Verify", false);
                    File.WriteAllText("Temp/MenuFlowVerification.txt", "PASS: title, main, shop, real generation, class selection, pause, preserved run, resume, existing pause ownership, teardown.");
                    EditorApplication.Exit(0);
                    return;
            }
            SessionState.SetInt("Menu.Stage", stage + 1);
        }
        catch (Exception e)
        {
            SessionState.SetBool("Menu.Verify", false);
            File.WriteAllText("Temp/MenuFlowVerification.txt", "FAIL: " + e);
            Debug.LogException(e);
            EditorApplication.Exit(1);
        }
    }
}

