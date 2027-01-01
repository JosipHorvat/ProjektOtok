using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

[DefaultExecutionOrder(-100)]
public sealed class SaveSlotMenu : MonoBehaviour
{
    private enum Prompt { None, Save, Replace, Delete, Load, Start, Deleted, Error }
    private static SaveSlotMenu current;
    private static int closedFrame = -1;
    public static bool BlocksInput => current || closedFrame == Time.frameCount;

    private const int PageSize = 6;
    private static readonly Color Ink = new(.008f,.048f,.028f);
    private static readonly Color Paper = new(.73f,1f,.76f);
    private static readonly Color Phosphor = new(.42f,1f,.56f);
    private static readonly Color Muted = new(.46f,.79f,.55f);
    private static readonly Color Red = new(1f,.63f,.37f);
    private Texture2D glass;
    private RectTransform sweep;
    private SaveManager manager;
    private CheckpointSavePoint checkpoint;
    private Player player;
    private bool newGame, saving, accept, pad, stickHeld, paused, navigation;
    private int selected, openedFrame;
    private float oldScale;
    private bool oldCursor;
    private CursorLockMode oldLock;
    private Prompt prompt;
    private GameObject content, previousSelection;
    private EventSystem events;
    private SaveSlotInfo[] info;
    private bool[] exists;
    private string message;
    private bool ShowingResult => prompt is Prompt.Deleted or Prompt.Error;

    public static void Open(CheckpointSavePoint point, Player target, bool startNewGame = false)
    {
        if (BlocksInput || !SaveManager.Instance || (SceneManagement.Instance && SceneManagement.Instance.IsLoading)) return;
        if (point && (!target || Time.timeScale <= 0 ||
            (GameManager.Instance && GameManager.Instance.IsGameplayInputLocked))) return;
        var go = new GameObject("Save slots", typeof(RectTransform), typeof(Canvas),
            typeof(CanvasScaler), typeof(GraphicRaycaster));
        current = go.AddComponent<SaveSlotMenu>();
        current.newGame = startNewGame && !point;
        current.Begin(point, target);
    }

    private void Begin(CheckpointSavePoint point, Player target)
    {
        checkpoint = point;
        player = target;
        saving = point;
        openedFrame = Time.frameCount;
        var canvas = GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 32000;
        var scaler = GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280,720);
        scaler.matchWidthOrHeight = Screen.width * 9 >= Screen.height * 16 ? 1 : 0;
        oldCursor = Cursor.visible;
        oldLock = Cursor.lockState;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        events = EventSystem.current;
        if (events)
        {
            previousSelection = events.currentSelectedGameObject;
            navigation = events.sendNavigationEvents;
            events.sendNavigationEvents = false;
            events.SetSelectedGameObject(null);
        }
        if (saving)
        {
            oldScale = Time.timeScale;
            paused = true;
            if (GameManager.Instance) GameManager.Instance.PauseGame();
            else { target.InputReader?.SetTemporaryGameplayInputLocked(true); Time.timeScale = 0; }
        }
        if (saving)
        {
            manager = SaveManager.Instance;
            bag = target.GetComponent<PlayerItemInventory>()?.Inventory;
            StartTerminal(false);
        }
        else ShowSlots(SaveManager.Instance);
    }

    private void ShowSlots(SaveManager service)
    {
        manager = service;
        Refresh();
        selected = newGame ? Mathf.Max(0, Array.IndexOf(exists, false)) :
            saving ? manager.ActiveSlot : Mathf.Max(0, Array.FindIndex(info, x => x.IsOccupied));
        Draw();
    }

    private void Refresh()
    {
        info = new SaveSlotInfo[manager.ConfiguredSlotCount];
        exists = new bool[info.Length];
        for (int i = 0; i < info.Length; i++)
        {
            info[i] = manager.GetSlotInfo(i);
            exists[i] = manager.SlotExists(i);
        }
    }

    private void Update()
    {
        if (sweep)
            sweep.anchoredPosition = new Vector2(0, 318 - (Time.unscaledTime % 5f) * 127);
        if (Time.frameCount == openedFrame) return;
        if (!manager || (saving && (!checkpoint || !player))) { Close(); return; }
        var k = Keyboard.current;
        var g = Gamepad.current;
        if (terminal)
        {
            UpdateTerminal(k, g);
            return;
        }
        var stick = g != null ? g.leftStick.ReadValue() : Vector2.zero;
        bool flick = !stickHeld && stick.magnitude > .6f;
        if (flick) stickHeld = true;
        if (stick.magnitude < .3f) stickHeld = false;
        bool gamepad = g != null && (g.wasUpdatedThisFrame &&
            (flick || g.dpad.IsPressed() || g.buttonSouth.isPressed || g.buttonEast.isPressed || g.buttonWest.isPressed));
        if (gamepad && !pad) { pad = true; Draw(); }
        if (pad && (k?.anyKey.wasPressedThisFrame == true || Mouse.current != null && Mouse.current.delta.ReadValue().sqrMagnitude > 1))
        { pad = false; Draw(); }

        if (k?.escapeKey.wasPressedThisFrame == true || g?.buttonEast.wasPressedThisFrame == true ||
            Mouse.current?.rightButton.wasPressedThisFrame == true) { Back(); return; }
        if (k?.deleteKey.wasPressedThisFrame == true || g?.buttonWest.wasPressedThisFrame == true)
        { if (prompt == Prompt.None) AskDelete(selected); return; }

        int delta = 0;
        if (k != null && (k.upArrowKey.wasPressedThisFrame || k.wKey.wasPressedThisFrame || k.leftArrowKey.wasPressedThisFrame || k.aKey.wasPressedThisFrame)) delta = -1;
        if (k != null && (k.downArrowKey.wasPressedThisFrame || k.sKey.wasPressedThisFrame || k.rightArrowKey.wasPressedThisFrame || k.dKey.wasPressedThisFrame)) delta = 1;
        if (g != null && (g.dpad.up.wasPressedThisFrame || g.dpad.left.wasPressedThisFrame)) delta = -1;
        if (g != null && (g.dpad.down.wasPressedThisFrame || g.dpad.right.wasPressedThisFrame)) delta = 1;
        if (flick) delta = (Mathf.Abs(stick.x)>Mathf.Abs(stick.y) ? stick.x : -stick.y) > 0 ? 1 : -1;
        if (delta != 0)
        {
            if (ShowingResult) return;
            if (prompt != Prompt.None) accept = delta > 0;
            else selected = (selected + delta + info.Length) % info.Length;
            message = null;
            Draw();
            return;
        }
        if (k?.spaceKey.wasPressedThisFrame == true || k?.enterKey.wasPressedThisFrame == true ||
            g?.buttonSouth.wasPressedThisFrame == true)
        {
            if (prompt == Prompt.None) Choose(selected);
            else if (!ShowingResult && accept) Commit();
            else Back();
        }
    }

    private void Choose(int i)
    {
        selected = i;
        message = null;
        if (saving) Ask(exists[i] ? Prompt.Replace : Prompt.Save);
        else if (newGame) Ask(Prompt.Start);
        else if (info[i].IsOccupied) Ask(Prompt.Load);
        else
        {
            message = exists[i] ? "This save is unreadable." : "This slot is empty.";
            Draw();
        }
    }

    private void AskDelete(int i)
    {
        if (saving || newGame || !exists[i] || !manager.Settings.showDeleteButton) return;
        selected = i;
        Ask(Prompt.Delete);
    }

    private void Ask(Prompt action)
    {
        message = null;
        prompt = action;
        accept = action is Prompt.Save or Prompt.Load || (action == Prompt.Start && !exists[selected]);
        Draw();
    }

    private void Commit()
    {
        switch (prompt)
        {
            case Prompt.Delete:
                prompt = manager.DeleteSlot(selected) ? Prompt.Deleted : Prompt.Error;
                message = "Could not delete the save. Check file permissions.";
                break;
            case Prompt.Start:
                if (SceneManagement.Instance && !SceneManagement.Instance.IsLoading)
                {
                    SceneManagement.Instance.StartNewGame(selected);
                    Close();
                    return;
                }
                prompt = Prompt.Error;
                message = "Could not start a new game.";
                break;
            case Prompt.Load:
                StartTerminal(true);
                return;
            case Prompt.Save:
            case Prompt.Replace:
                StartTerminal(true);
                return;
            default: return;
        }
        if (prompt != Prompt.Error) message = null;
        Refresh();
        Draw();
    }

    private void Back()
    {
        if (prompt is Prompt.None) { Close(); return; }
        prompt = Prompt.None;
        message = null;
        Draw();
    }

    private void Close()
    {
        gameObject.SetActive(false);
        Destroy(gameObject);
    }

    private void OnDisable()
    {
        if (driveSound) Destroy(driveSound);
        if (glass) Destroy(glass);
        if (current != this) return;
        current = null;
        closedFrame = Time.frameCount;
        if (events)
        {
            events.sendNavigationEvents = navigation;
            events.SetSelectedGameObject(previousSelection ? previousSelection : null);
        }
        Cursor.lockState = oldLock;
        Cursor.visible = oldCursor;
        if (!paused) return;
        if (GameManager.Instance) GameManager.Instance.ResumeGame();
        else if (player) player.InputReader?.SetTemporaryGameplayInputLocked(false);
        Time.timeScale = oldScale;
    }

    private RectTransform Rect(string label, float x, float y, float w, float h)
    {
        var t = (RectTransform)new GameObject(label, typeof(RectTransform)).transform;
        t.SetParent(content.transform, false);
        t.anchoredPosition = new Vector2(x+w/2-640,360-y-h/2);
        t.sizeDelta = new Vector2(w,h);
        return t;
    }

    private Image Panel(float x,float y,float w,float h,Color color,Action click = null)
    {
        var image = Rect("Panel",x,y,w,h).gameObject.AddComponent<Image>();
        image.color = color;
        if (click != null)
        {
            var button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.navigation = new Navigation {mode=Navigation.Mode.None};
            button.onClick.AddListener(() => { if (Time.frameCount != openedFrame) click(); });
        }
        return image;
    }

    private void Text(string value,float x,float y,float w,float h,float size,Color color,bool title=false,bool centered=false)
    {
        var text = Rect(value,x,y,w,h).gameObject.AddComponent<TextMeshProUGUI>();
        text.fontStyle = title ? FontStyles.Bold : FontStyles.Normal;
        text.text = "<mspace=0.56em>" + value + "</mspace>";
        text.fontSize = size;
        text.color = color;
        text.alignment = centered ? TextAlignmentOptions.Center : TextAlignmentOptions.MidlineLeft;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.overflowMode = TextOverflowModes.Ellipsis;
        text.raycastTarget = false;
    }

    private ItemInventory bag;
    private TextMeshProUGUI terminal;
    private float started;
    private bool driveActive, finished, hasDisk;
    private Image progress;
    private TextMeshProUGUI driveStatus;
    private AudioSource drive;
    private AudioClip driveSound;

    private void PlayDrive(bool complete)
    {
        if (!drive) drive = gameObject.AddComponent<AudioSource>();
        drive.ignoreListenerPause = true;
        if (driveSound) Destroy(driveSound);
        const int rate = 22050;
        float[] samples = new float[complete ? 6400 : 32000];
        var noise = new System.Random(7);
        for (int i = 0; i < samples.Length; i++)
        {
            float t = i / (float)rate;
            float click = Mathf.Exp(-120 * (t % (complete ? .2f : .127f)));
            float tone = complete ? Mathf.Sin(5530*t)*Mathf.Exp(-16*t) : .15f*Mathf.Sin(590*t);
            samples[i] = .14f * (click * (float)(noise.NextDouble()*2-1) + tone) * Mathf.Clamp01((samples.Length-i)/500f);
        }
        driveSound = AudioClip.Create("Archive drive",samples.Length,1,rate,false);
        driveSound.SetData(samples,0);
        drive.clip = driveSound;
        drive.Play();
    }

    private void StartTerminal(bool active)
    {
        driveActive = active;
        finished = false;
        hasDisk = SaveManager.FindDisk(bag) != null;
        started = Time.unscaledTime;
        openedFrame = Time.frameCount;
        ResetContent();
        DrawMonitor();
        var green = Phosphor;
        terminal = Rect("Archive CRT",215,135,860,380).gameObject.AddComponent<TextMeshProUGUI>();
        terminal.fontSize = 27;
        terminal.color = green;
        terminal.raycastTarget = false;
        terminal.richText = false;
        if (active)
        {
            Panel(215,390,645,23,new Color(.06f,.19f,.11f));
            progress = Panel(215,390,645,23,green);
            PlayDrive(false);
            driveStatus = Rect("Write result",215,427,860,95).gameObject.AddComponent<TextMeshProUGUI>();
            driveStatus.fontSize = 27;
            driveStatus.color = green;
            progress.rectTransform.pivot = new Vector2(0, .5f);
            progress.rectTransform.anchoredPosition = new Vector2(-425, -41.5f);
            progress.rectTransform.localScale = new Vector3(0,1,1);
        }
        Text(active ? "DRIVE A   /   PLEASE WAIT" : hasDisk ?
            "Space / A / Click    Insert disk        Esc / B    Cancel" : "No floppy disk in your case.     Esc / B    Close",
            215,545,860,45,21,green);
        DrawGlass();
    }

    private void UpdateTerminal(Keyboard k, Gamepad g)
    {
        float t = Time.unscaledTime - started;
        bool confirm = k?.spaceKey.wasPressedThisFrame == true || k?.enterKey.wasPressedThisFrame == true ||
            g?.buttonSouth.wasPressedThisFrame == true || Mouse.current?.leftButton.wasPressedThisFrame == true;
        bool cancel = k?.escapeKey.wasPressedThisFrame == true || g?.buttonEast.wasPressedThisFrame == true ||
            Mouse.current?.rightButton.wasPressedThisFrame == true;
        const string header = "OTOK INDUSTRIAL SYSTEMS\nOS VERSION 3.20\n\nARCHIVE TERMINAL 07\n---------------------------------------\n";
        if (!driveActive)
        {
            terminal.text = header + "> INSERT FLOPPY DISK" + (t % 1 < .55f ? "_" : "");
            terminal.maxVisibleCharacters = (int)(t * 145);
            if (cancel || (confirm && !hasDisk)) Close();
            else if (confirm) ShowSlots(manager);
            return;
        }

        if (prompt == Prompt.Load)
        {
            float read = Mathf.Clamp01(t / 1.05f);
            progress.rectTransform.localScale = new Vector3(read,1,1);
            terminal.text = header + $"> DRIVE A   /   SLOT {selected+1:00}\n> READING CASE RECORDS...   {Mathf.RoundToInt(read*100)}%";
            if (read < 1) return;
            if (SceneManagement.Instance && !SceneManagement.Instance.IsLoading &&
                SceneManagement.Instance.LoadSavedGame(selected))
            {
                Close();
                return;
            }
            prompt = Prompt.Error;
            message = "Could not load this save. Try another slot.";
            Draw();
            return;
        }

        float fraction = Mathf.Clamp01((t-.28f)/1.3f);
        if (!finished && fraction >= 1)
        {
            finished = true;
            if (!manager.SaveCheckpoint(selected, checkpoint.CheckpointId, player.transform.position,
                prompt == Prompt.Replace, bag))
            {
                prompt = Prompt.Error;
                message = "Write failed. Disk retained. Check storage and try again.";
                Refresh();
                Draw();
                return;
            }
            PlayDrive(true);
        }
        progress.rectTransform.localScale = new Vector3(fraction,1,1);
        terminal.text = header + "> DISK DETECTED\n> WRITING CASE RECORDS...   " + Mathf.RoundToInt(fraction*100) + "%";
        if (finished) driveStatus.text = t > 2.1f ? "> RECORDS SAVED\n> DISK EJECTED_" : "> RECORDS SAVED";
        if (t > 3.1f || (finished && (confirm || cancel))) Close();
    }

    private void ResetContent()
    {
        if (content)
        {
            content.SetActive(false);
            if (Application.isPlaying) Destroy(content);
            else DestroyImmediate(content);
        }
        content = new GameObject("Case records", typeof(RectTransform));
        content.transform.SetParent(transform,false);
        terminal = null;
    }

    private void DrawMonitor()
    {
        Panel(-1500,-1200,4300,3200,new Color(.009f,.012f,.011f));
        Panel(49,12,1182,696,new Color(.37f,.30f,.20f));
        Panel(49,8,1182,692,new Color(.79f,.72f,.55f));
        Panel(62,21,1156,666,new Color(.32f,.27f,.19f));
        Panel(68,27,1144,654,new Color(.044f,.054f,.042f));
        Panel(78,37,1124,634,Ink);
        Panel(1126,689,25,5,Phosphor);
    }

    private void DrawGlass()
    {
        if (!glass)
        {
            glass = new Texture2D(280,634,TextureFormat.RGBA32,false);
            var pixels = new Color32[280*634];
            for (int y=0;y<634;y++)
            for (int x=0;x<280;x++)
            {
                float edge = Mathf.Pow((x-139.5f)/140,8) + Mathf.Pow((y-316.5f)/317,8);
                pixels[y*280+x] = new Color(0,.025f,.01f,edge*.23f + (y%4==0 ? .14f : 0));
            }
            glass.SetPixels32(pixels);
            glass.Apply(false,true);
        }
        var overlay = Rect("CRT glass",78,37,1124,634).gameObject.AddComponent<RawImage>();
        overlay.texture = glass;
        overlay.raycastTarget = false;
        var line = Panel(78,38,1124,3,new Color(.36f,1,.49f,.055f));
        line.raycastTarget = false;
        sweep = line.rectTransform;
    }

    private void Draw()
    {
        ResetContent();
        DrawMonitor();
        int start = selected / PageSize * PageSize;
        int pages = (info.Length + PageSize - 1) / PageSize;
        string heading = newGame ? "CHOOSE A SLOT" : "ARCHIVE  /  A:";
        if (pages > 1) heading += $"    {start / PageSize + 1} / {pages}";
        Text("OTOK INDUSTRIAL SYSTEMS   /   OS 3.20",112,46,660,22,16,Muted);
        Text(newGame ? "> NEW GAME" : saving ? "> SAVE GAME" : "> LOAD GAME",110,68,650,46,34,Paper,true);
        Text(heading,848,66,312,44,20,Phosphor,true,true);
        Panel(110,120,1060,1,Phosphor);
        Text("SLOT",124,129,94,32,17,Muted,true,true);
        Text("AREA",250,129,300,32,17,Muted,true);
        Text("PLAY TIME",644,129,170,32,17,Muted,true,true);
        Text("LAST SAVED",855,129,295,32,17,Muted,true,true);
        for (int i=start; i<Mathf.Min(info.Length,start+PageSize); i++)
        {
            int index=i;
            var slot=info[i];
            float y=170+(i-start)*69;
            bool focus=i==selected;
            Color fg = focus ? Ink : Muted;
            Panel(110,y,1060,63,focus ? Phosphor : new Color(.015f,.088f,.047f),()=>Choose(index));
            if (focus) Text(">",113,y,27,63,24,Ink,true,true);
            Panel(228,y+13,1,37,focus ? Ink : Muted).raycastTarget=false;
            Text((i+1).ToString("00"),124,y,94,63,25,fg,true,true);
            Text(slot.IsOccupied ? slot.SceneName : exists[i] ? "Unreadable save" : "Empty slot",
                250,y,380,63,slot.IsOccupied ? 23 : 20,!focus && exists[i] && !slot.IsOccupied ? Red : fg,slot.IsOccupied);
            if (slot.IsOccupied)
            {
                var t=TimeSpan.FromSeconds(Mathf.Clamp(slot.PlaytimeSeconds,0,315360000));
                Text($"{(int)t.TotalHours:00}h {t.Minutes:00}m",644,y,170,63,21,fg,false,true);
                if (DateTimeOffset.TryParse(slot.LastSavedAtUtc,out var date))
                    Text(date.LocalDateTime.ToString("dd MMM yyyy   HH:mm",System.Globalization.CultureInfo.InvariantCulture),
                        855,y,295,63,20,fg,false,true);
            }
        }
        Panel(110,602,1060,1,Phosphor);
        if (prompt == Prompt.None && message != null)
            Text(message,110,579,1060,23,17,Phosphor,false,true);
        bool showDelete = !saving && !newGame && manager.Settings.showDeleteButton;
        float x = showDelete ? 310 : 420;
        Hint(x, "W / S", "D-pad", "Move", Paper);
        Hint(x+220, "Space", "A", "Select", Paper);
        if (showDelete) Hint(x+440, "Del", "X", "Delete", exists[selected] ? Red : Muted);
        Hint(x+(showDelete ? 660 : 440), "Esc", "B", "Back", Paper);
        if (prompt != Prompt.None) DrawDialog();
        DrawGlass();
    }

    private void Hint(float center, string keyboard, string controller, string action, Color color)
    {
        Text("[" + (pad ? controller : keyboard) + "]",center-104,620,100,40,19,Phosphor,true,true);
        Text(action.ToUpperInvariant(),center+5,620,110,40,19,color,true);
    }

    private void DrawDialog()
    {
        var slot = info[selected];
        string number = (selected + 1).ToString("00");
        string record = slot.IsOccupied ? slot.SceneName : exists[selected] ? "Unreadable save" : "Empty slot";
        if (slot.IsOccupied && DateTimeOffset.TryParse(slot.LastSavedAtUtc, out var date))
            record += "   /   " + date.LocalDateTime.ToString("dd MMM yyyy   HH:mm", System.Globalization.CultureInfo.InvariantCulture);

        var (title, detail, action) = prompt switch
        {
            Prompt.Save => ("Save your progress?", "Saving uses one floppy disk.", "Save"),
            Prompt.Replace => ("Overwrite this save?", "Replace this record and use one floppy disk?", "Overwrite"),
            Prompt.Delete => ("Delete this save?", "This permanently deletes the selected save.", "Delete"),
            Prompt.Load => ("Load this save?", "Resume from the saved checkpoint.", "Load"),
            Prompt.Start => ("Start a new game?", exists[selected]
                ? "Your old save stays until you overwrite it at a save point."
                : "Save at a save point to keep your progress.", "Start"),
            Prompt.Deleted => ("Save deleted", "This slot is now available.", "OK"),
            _ => ("Action failed", message, "Back")
        };

        bool warning = prompt is Prompt.Replace or Prompt.Delete or Prompt.Error;
        Color accent = warning ? Red : ShowingResult ? new Color(.42f,.93f,.73f) : Phosphor;
        Panel(-800,-800,2880,2320,new Color(0,0,0,.78f));
        Panel(280,207,720,306,accent);
        Panel(282,209,716,302,Ink);
        Text($"SLOT {number}    /    {record}",310,226,660,32,18,accent,true,true);
        Panel(322,268,636,1,accent).raycastTarget = false;
        Text(title,305,277,670,55,33,Paper,true,true);
        Text(detail,298,334,684,40,20,Muted,false,true);
        if (ShowingResult)
        {
            Panel(510,406,260,58,accent,Back);
            Text(action,510,406,260,58,22,Ink,true,true);
            return;
        }
        Panel(354,390,270,56,accept ? Ink : Phosphor,Back);
        Text("Cancel",354,390,270,56,22,accept ? Paper : Ink,true,true);
        Panel(656,390,270,56,accept ? accent : Ink,Commit);
        Text(action,656,390,270,56,22,accept ? Ink : accent,true,true);
        Text(pad ? "D-pad   Choose      A   Confirm      B   Cancel" :
            "A / D   Choose      Space   Confirm      Esc   Cancel",310,457,660,34,17,Muted,false,true);
    }
}
