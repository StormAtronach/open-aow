// Translated from AoWReg.pas.
using System.Globalization;
using Aow.Rtl;
using static Aow.Rtl.DelphiConversions;
using static Aow.Rtl.DelphiStrings;

namespace Aow.Game;

// { ot=1 }
// inherited TRegistry fields
public sealed partial class GameSettings : DelphiRegistry
{
    // AoWReg.pas:128
    public void AssociateMapFiles(string executable)
        /* TODO: Implement Registry.RootKey in the platform or editor service. */
        => throw new NotImplementedException();

    // AoWReg.pas:141
    public void Int32(string key, string name, ref int value, ReadWriteMode mode)
    {
        if (OpenKey($"\\Software\\Triumph Studios\\Age of Wonders\\{key}", create: true))
        {
            switch (mode)
            {
                case ReadWriteMode.Read:
                    if (ValueExists(name))
                    {
                        value = ReadInteger(name);
                    }

                    break;
                case ReadWriteMode.Write:
                    WriteInteger(name, value);
                    break;
                default:
                    break;
            }

            CloseKey();
        }
    }

    // AoWReg.pas:153
    public void Boolean(string key, string name, ref bool value, ReadWriteMode mode)
    {
        if (OpenKey($"\\Software\\Triumph Studios\\Age of Wonders\\{key}", create: true))
        {
            switch (mode)
            {
                case ReadWriteMode.Read:
                    if (ValueExists(name))
                    {
                        value = ReadBool(name);
                    }

                    break;
                case ReadWriteMode.Write:
                    WriteBool(name, value);
                    break;
                default:
                    break;
            }

            CloseKey();
        }
    }

    // AoWReg.pas:165
    public void String(string key, string name, ref string value, ReadWriteMode mode)
    {
        if (OpenKey($"\\Software\\Triumph Studios\\Age of Wonders\\{key}", create: true))
        {
            switch (mode)
            {
                case ReadWriteMode.Read:
                    if (ValueExists(name))
                    {
                        value = ReadString(name);
                    }

                    break;
                case ReadWriteMode.Write:
                    WriteString(name, value);
                    break;
                default:
                    break;
            }

            CloseKey();
        }
    }

    // AoWReg.pas:177
    public void Bytes(string key, string name, Span<byte> buffer, int byteCount, ReadWriteMode mode)
    {
        if (OpenKey($"\\Software\\Triumph Studios\\Age of Wonders\\{key}", create: true))
        {
            switch (mode)
            {
                case ReadWriteMode.Read:
                    if (ValueExists(name))
                    {
                        _ = ReadBinaryData(name, buffer: buffer, byteCount: byteCount);
                    }

                    break;
                case ReadWriteMode.Write:
                    WriteBinaryData(name, buffer: buffer, byteCount: byteCount);
                    break;
                default:
                    break;
            }

            CloseKey();
        }
    }

    // AoWReg.pas:227
    public void Rectangle(string key, string name, ref Rect rectangle, ReadWriteMode mode)
    {
        if (OpenKey($"\\Software\\Triumph Studios\\Age of Wonders\\{key}", create: true))
        {
            string text;
            switch (mode)
            {
                case ReadWriteMode.Read:
                    if (ValueExists(name))
                    {
                        text = ReadString(name);
                        rectangle = StringToRectangle(text);
                    }

                    break;
                case ReadWriteMode.Write:
                    text = RectangleToString(rectangle);
                    WriteString(name, text);
                    break;
                default:
                    break;
            }

            CloseKey();
        }
    }

    // AoWReg.pas:250
    public Rect GetRectangle(int index)
    {
        Rect result;
        if (index >= 0)
        {
            result = default;
            Rectangle("General\\rectangles", name: index.ToString(CultureInfo.InvariantCulture), rectangle: ref result, mode: ReadWriteMode.Read);
        }
        else
        {
            result = default;
        }

        return result;
    }

    // AoWReg.pas:260
    public void SetRectangle(int index, Rect value)
    {
        if (index >= 0)
        {
            Rectangle("General\\rectangles", name: index.ToString(CultureInfo.InvariantCulture), rectangle: ref value, mode: ReadWriteMode.Write);
        }
    }

    // AoWReg.pas:266
    public bool GetBoolean(int index)
    {
        bool result = default;
        // { Original leaves Result uninitialized for a missing nonnegative index. }
        if (index >= 0)
        {
            Boolean("General\\booleans", name: index.ToString(CultureInfo.InvariantCulture), value: ref result, mode: ReadWriteMode.Read);
        }
        else
        {
            result = false;
        }

        return result;
    }

    // AoWReg.pas:274
    public void SetBoolean(int index, bool value)
    {
        if (index >= 0)
        {
            Boolean("General\\booleans", name: index.ToString(CultureInfo.InvariantCulture), ref value, mode: ReadWriteMode.Write);
        }
    }

    // AoWReg.pas:280
    public string GetString(int index)
    {
        string result = "";
        if (index >= 0)
        {
            String("General\\strings", index.ToString(CultureInfo.InvariantCulture), ref result, mode: ReadWriteMode.Read);
        }
        else
        {
            result = "";
        }

        return result;
    }

    // AoWReg.pas:287
    public void SetString(int index, string value)
    {
        if (index >= 0)
        {
            String("General\\strings", index.ToString(CultureInfo.InvariantCulture), ref value, mode: ReadWriteMode.Write);
        }
    }

    // AoWReg.pas:293
    public int GetInteger(int index)
    {
        int result = default;
        // { Original leaves Result uninitialized for a missing nonnegative index. }
        if (index >= 0)
        {
            Int32("General\\integers", index.ToString(CultureInfo.InvariantCulture), ref result, mode: ReadWriteMode.Read);
        }
        else
        {
            result = 0;
        }

        return result;
    }

    // AoWReg.pas:301
    public void SetInteger(int index, int value)
    {
        if (index >= 0)
        {
            Int32("General\\integers", index.ToString(CultureInfo.InvariantCulture), ref value, mode: ReadWriteMode.Write);
        }
    }

    // AoWReg.pas:307
    public bool Developer => false;

    // AoWReg.pas:329
    public bool GetSkipIntro()
    {
        bool result = false;
        Boolean("General", name: "Skip Intro", value: ref result, mode: ReadWriteMode.Read);
        return result;
    }

    // AoWReg.pas:335
    public void SetSkipIntro(bool enabled) => Boolean("General", name: "Skip Intro", value: ref enabled, mode: ReadWriteMode.Write);

    // AoWReg.pas:340
    public int GetDisplayMode()
    {
        int result = 1;
        Int32("Video", "Display Mode", ref result, mode: ReadWriteMode.Read);
        return result;
    }

    // AoWReg.pas:346
    public void SetDisplayMode(int displayMode) => Int32("Video", "Display Mode", ref displayMode, mode: ReadWriteMode.Write);

    // AoWReg.pas:351
    public int GetDisplayWidth()
    {
        int result = 640;
        Int32("Video", "Display Width", ref result, mode: ReadWriteMode.Read);
        return result;
    }

    // AoWReg.pas:357
    public void SetDisplayWidth(int width) => Int32("Video", "Display Width", ref width, mode: ReadWriteMode.Write);

    // AoWReg.pas:362
    public int GetDisplayHeight()
    {
        int result = 480;
        Int32("Video", "Display Height", ref result, mode: ReadWriteMode.Read);
        return result;
    }

    // AoWReg.pas:368
    public void SetDisplayHeight(int height) => Int32("Video", "Display Height", ref height, mode: ReadWriteMode.Write);

    // AoWReg.pas:373
    public bool GetSurfaceInVideoMemory()
    {
        bool result = false;
        Boolean("Video", name: "Surface In VMem", value: ref result, mode: ReadWriteMode.Read);
        return result;
    }

    // AoWReg.pas:379
    public void SetSurfaceInVideoMemory(bool isInVideoMemory) => Boolean("Video", name: "Surface In VMem", value: ref isInVideoMemory, mode: ReadWriteMode.Write);

    // AoWReg.pas:384
    public bool GetAllowResolutionSwitches()
    {
        bool result = false;
        Boolean("Video", name: "Allow Resolution Switches", value: ref result, mode: ReadWriteMode.Read);
        return result;
    }

    // AoWReg.pas:390
    public void SetAllowResolutionSwitches(bool enabled) => Boolean("Video", name: "Allow Resolution Switches", value: ref enabled, mode: ReadWriteMode.Write);

    // AoWReg.pas:395
    public bool GetDebugMode()
    {
        bool result = false;
        Boolean("General", name: "Debug Mode", value: ref result, mode: ReadWriteMode.Read);
        return result;
    }

    // AoWReg.pas:401
    public void SetDebugMode(bool enabled) => Boolean("General", name: "Debug Mode", value: ref enabled, mode: ReadWriteMode.Write);

    // AoWReg.pas:406
    public string GetRootDirectory()
    {
        string result = "";
        String("General", "Root Directory", ref result, mode: ReadWriteMode.Read);
        return result;
    }

    // AoWReg.pas:412
    public void SetRootDirectory(string directory) => String("General", "Root Directory", ref directory, mode: ReadWriteMode.Write);

    // AoWReg.pas:428
    public void SetLanguage(Language language)
    {
        int languageOrdinal = (int)language;
        Int32("General", "Language", ref languageOrdinal, mode: ReadWriteMode.Write);
    }

    // AoWReg.pas:436
    public int GetSoundQuality()
    {
        int result = 3;
        Int32("Sound", "Sound Quality", ref result, mode: ReadWriteMode.Read);
        return result;
    }

    // AoWReg.pas:442
    public void SetSoundQuality(int quality) => Int32("Sound", "Sound Quality", ref quality, mode: ReadWriteMode.Write);

    // AoWReg.pas:447
    public int GetMusicVolume()
    {
        int result = 50;
        Int32("Sound", "Music Volume", ref result, mode: ReadWriteMode.Read);
        return result;
    }

    // AoWReg.pas:453
    public void SetMusicVolume(int volume) => Int32("Sound", "Music Volume", ref volume, mode: ReadWriteMode.Write);

    // AoWReg.pas:458
    public int GetSfxVolume()
    {
        int result = 50;
        Int32("Sound", "SFX Volume", ref result, mode: ReadWriteMode.Read);
        return result;
    }

    // AoWReg.pas:464
    public void SetSfxVolume(int volume) => Int32("Sound", "SFX Volume", ref volume, mode: ReadWriteMode.Write);

    // AoWReg.pas:469
    public Rect GetMainWindowPosition()
    {
        Rect result = default;
        Rectangle("Workspace", name: "Main Window Position", rectangle: ref result, mode: ReadWriteMode.Read);
        return result;
    }

    // AoWReg.pas:475
    public void SetMainWindowPosition(Rect rectangle) => Rectangle("Workspace", name: "Main Window Position", ref rectangle, mode: ReadWriteMode.Write);

    // AoWReg.pas:480
    public WindowState GetMainWindowState()
    {
        int windowStateOrdinal = 0;
        Int32("Workspace", "Main Window State", ref windowStateOrdinal, mode: ReadWriteMode.Read);
        return (WindowState)windowStateOrdinal;
    }

    // AoWReg.pas:489
    public void SetMainWindowState(WindowState windowState)
    {
        int windowStateOrdinal = (int)windowState;
        Int32("Workspace", "Main Window State", ref windowStateOrdinal, mode: ReadWriteMode.Write);
    }

    // AoWReg.pas:497
    public Rect GetMapWindowPosition()
    {
        Rect result = default;
        Rectangle("Workspace", name: "Map Window Position", rectangle: ref result, mode: ReadWriteMode.Read);
        return result;
    }

    // AoWReg.pas:503
    public void SetMapWindowPosition(Rect rectangle) => Rectangle("Workspace", name: "Map Window Position", ref rectangle, mode: ReadWriteMode.Write);

    // AoWReg.pas:508
    public bool GetShadowsEnabled()
    {
        bool result = true;
        Boolean("Video", name: "Shadows Enabled", value: ref result, mode: ReadWriteMode.Read);
        return result;
    }

    // AoWReg.pas:514
    public void SetShadowsEnabled(bool enabled) => Boolean("Video", name: "Shadows Enabled", value: ref enabled, mode: ReadWriteMode.Write);

    // AoWReg.pas:519
    public bool GetSfxEnabled()
    {
        bool result = true;
        Boolean("Sound", name: "Sound Effects Enabled", value: ref result, mode: ReadWriteMode.Read);
        return result;
    }

    // AoWReg.pas:525
    public void SetSfxEnabled(bool enabled) => Boolean("Sound", name: "Sound Effects Enabled", value: ref enabled, mode: ReadWriteMode.Write);

    // AoWReg.pas:530
    public bool GetMusicEnabled()
    {
        bool result = true;
        Boolean("Sound", name: "Music Enabled", value: ref result, mode: ReadWriteMode.Read);
        return result;
    }

    // AoWReg.pas:536
    public void SetMusicEnabled(bool enabled) => Boolean("Sound", name: "Music Enabled", value: ref enabled, mode: ReadWriteMode.Write);

    // AoWReg.pas:541
    public bool GetUseDirectSound()
    {
        bool result = false;
        Boolean("Sound", name: "Use DirectSound", value: ref result, mode: ReadWriteMode.Read);
        return result;
    }

    // AoWReg.pas:547
    public void SetUseDirectSound(bool enabled) => Boolean("Sound", name: "Use DirectSound", value: ref enabled, mode: ReadWriteMode.Write);

    // AoWReg.pas:552
    public DetailLevel GetDetailLevel()
    {
        int detailLevelOrdinal = 2;
        Int32("Workspace", "Detail Level", ref detailLevelOrdinal, mode: ReadWriteMode.Read);
        return (DetailLevel)detailLevelOrdinal;
    }

    // AoWReg.pas:561
    public void SetDetailLevel(DetailLevel detailLevel)
    {
        int detailLevelOrdinal = (int)detailLevel;
        Int32("Workspace", "Detail Level", ref detailLevelOrdinal, mode: ReadWriteMode.Write);
    }

    // AoWReg.pas:569
    public string GetStartupDirectory()
    {
        string result = "";
        String("General", "Startup Directory", ref result, mode: ReadWriteMode.Read);
        return result;
    }

    // AoWReg.pas:575
    public void SetStartupDirectory(string directory) => String("General", "Startup Directory", ref directory, mode: ReadWriteMode.Write);

    // AoWReg.pas:580
    public bool GetLogTokenEvents()
    {
        bool result = false;
        Boolean("General", name: "Log Token Events", value: ref result, mode: ReadWriteMode.Read);
        return result;
    }

    // AoWReg.pas:586
    public void SetLogTokenEvents(bool enabled) => Boolean("General", name: "Log Token Events", value: ref enabled, mode: ReadWriteMode.Write);

    // AoWReg.pas:591
    public bool GetAutoSave()
    {
        bool result = true;
        Boolean("General", name: "Auto Save", value: ref result, mode: ReadWriteMode.Read);
        return result;
    }

    // AoWReg.pas:597
    public void SetAutoSave(bool enabled) => Boolean("General", name: "Auto Save", value: ref enabled, mode: ReadWriteMode.Write);

    // AoWReg.pas:602
    public bool GetAutoDebugSave()
    {
        bool result = false;
        Boolean("General", name: "Auto Debug Save", value: ref result, mode: ReadWriteMode.Read);
        return result;
    }

    // AoWReg.pas:608
    public void SetAutoDebugSave(bool enabled) => Boolean("General", name: "Auto Debug Save", value: ref enabled, mode: ReadWriteMode.Write);

    // AoWReg.pas:613
    public bool GetFastMovementEnabled()
    {
        bool result = false;
        Boolean("General", name: "Fast Movement Enabled", value: ref result, mode: ReadWriteMode.Read);
        return result;
    }

    // AoWReg.pas:619
    public void SetFastMovementEnabled(bool enabled) => Boolean("General", name: "Fast Movement Enabled", value: ref enabled, mode: ReadWriteMode.Write);

    // AoWReg.pas:646
    public CombatResolveMode GetCombatResolveMode()
    {
        CombatResolveMode result = CombatResolveMode.Choose;
        Bytes("General", name: "Combat Resolve Mode", buffer: Rtl.Bytes.Of(ref result), byteCount: 1, mode: ReadWriteMode.Read);
        return result;
    }

    // AoWReg.pas:652
    public void SetCombatResolveMode(CombatResolveMode combatResolveMode) => Bytes("General", name: "Combat Resolve Mode", buffer: Rtl.Bytes.Of(ref combatResolveMode), byteCount: 1, mode: ReadWriteMode.Write);

    // AoWReg.pas:657
    public MovementSpeed GetMovementSpeed()
    {
        MovementSpeed result = MovementSpeed.Normal;
        Bytes("General", name: "Movement Speed", buffer: Rtl.Bytes.Of(ref result), byteCount: 1, mode: ReadWriteMode.Read);
        return result;
    }

    // AoWReg.pas:663
    public void SetMovementSpeed(MovementSpeed movementSpeed) => Bytes("General", name: "Movement Speed", buffer: Rtl.Bytes.Of(ref movementSpeed), byteCount: 1, mode: ReadWriteMode.Write);

    // AoWReg.pas:668
    public string GetLocalEmailAddress()
    {
        string result = "";
        String("Email", "Local Email Address", ref result, mode: ReadWriteMode.Read);
        return result;
    }

    // AoWReg.pas:674
    public void SetLocalEmailAddress(string address) => String("Email", "Local Email address", ref address, mode: ReadWriteMode.Write);

    // AoWReg.pas:679
    public string GetSmtpServer()
    {
        string result = "";
        String("Email", "SMTP Server", ref result, mode: ReadWriteMode.Read);
        return result;
    }

    // AoWReg.pas:685
    public void SetSmtpServer(string server) => String("Email", "SMTP Server", ref server, mode: ReadWriteMode.Write);

    // AoWReg.pas:690
    public string GetPop3Server()
    {
        string result = "";
        String("Email", "POP3 Server", ref result, mode: ReadWriteMode.Read);
        return result;
    }

    // AoWReg.pas:696
    public void SetPop3Server(string server) => String("Email", "POP3 Server", ref server, mode: ReadWriteMode.Write);

    // AoWReg.pas:710
    public string GetPop3UserName()
    {
        string result = "";
        String("Email", "POP3 UserName", ref result, mode: ReadWriteMode.Read);
        return result;
    }

    // AoWReg.pas:716
    public void SetPop3UserName(string userName) => String("Email", "POP3 UserName", ref userName, mode: ReadWriteMode.Write);

    // AoWReg.pas:721
    public string GetPop3Password()
    {
        string result = "";
        String("Email", "POP3 Password", ref result, mode: ReadWriteMode.Read);
        result = TransformPassword(result);
        return result;
    }

    // AoWReg.pas:728
    public void SetPop3Password(string password)
    {
        password = TransformPassword(password);
        String("Email", "POP3 Password", ref password, mode: ReadWriteMode.Write);
    }

    // AoWReg.pas:734
    public string GetAttachmentDirectory()
    {
        string result = "";
        String("Email", "Attachment Directory", ref result, mode: ReadWriteMode.Read);
        return result;
    }

    // AoWReg.pas:740
    public void SetAttachmentDirectory(string directory)
    {
        if (directory.Length > 0 && directory[^1] != 92)
        {
            directory += "\\";
        }

        String("Email", "Attachment Directory", ref directory, mode: ReadWriteMode.Write);
    }

    // AoWReg.pas:747
    public int GetCheckEmailFrequency()
    {
        int result = 1;
        Int32("Email", "Check Email Frequency", ref result, mode: ReadWriteMode.Read);
        return result;
    }

    // AoWReg.pas:753
    public void SetCheckEmailFrequency(int frequency) => Int32("Email", "Check Email Frequency", ref frequency, mode: ReadWriteMode.Write);

    // AoWReg.pas:758
    public int GetEmailGamesCrc()
    {
        string serialNumber = "";
        String("General", "Serial number", ref serialNumber, mode: ReadWriteMode.Read);
        try
        {
            int dashPosition = Pos("-", haystack: serialNumber);
            // { Original tests against -1 although Pos returns 0 when absent. }
            if (dashPosition != -1)
            {
                serialNumber = Copy(serialNumber, index: dashPosition + 1, count: serialNumber.Length - dashPosition);
                dashPosition = Pos("-", haystack: serialNumber);
                if (dashPosition != -1)
                {
                    serialNumber = Copy(serialNumber, index: 1, count: dashPosition - 1);
                    if (!IsEmpty(serialNumber))
                    {
                        return HexToInt(serialNumber);
                    }
                }
            }
        }
        catch
        {
            return 0;
        }

        return 0;
    }

    // AoWReg.pas:783
    public void SetEmailGamesCrc(int checksum)
    {
        string serialNumber = $"4G5F6JHH-{unchecked((uint)checksum).ToString("X8", provider: CultureInfo.InvariantCulture)}-6AG66554-98LK0FG3";
        String("General", "Serial number", ref serialNumber, mode: ReadWriteMode.Write);
    }

    // AoWReg.pas:791
    public void RegisterDPlayLobbyServer()
        /* TODO: Implement Registry.RootKey in the platform or editor service. */
        => throw new NotImplementedException();

    // Automatic and English retain the shipped forcing behavior.
    public Language GetLanguage()
    {
        int languageOrdinal = 0;
        Int32("General", "Language", ref languageOrdinal, mode: ReadWriteMode.Read);
        return languageOrdinal is >= 2 and <= 5 ? (Language)languageOrdinal : Language.English;
    }

    private static Rect StringToRectangle(string rectangleText)
    {
        Rect result = default;
        int commaPosition = Pos(",", haystack: rectangleText);
        int partIndex = 0;
        while (!IsEmpty(rectangleText) && partIndex != 4)
        {
            string text;
            if (commaPosition != 0)
            {
                text = Copy(rectangleText, index: 1, count: commaPosition - 1);
                rectangleText = Delete(rectangleText, index: 1, count: commaPosition);
            }
            else
            {
                text = rectangleText;
                rectangleText = "";
            }
            int partValue = (!IsEmpty(text)) ? StrToInt(text) : 0;
            switch (partIndex)
            {
                case 0:
                    result.Left = partValue;
                    break;
                case 1:
                    result.Top = partValue;
                    break;
                case 2:
                    result.Right = partValue;
                    break;
                case 3:
                    result.Bottom = partValue;
                    break;
                default:
                    break;
            }
            commaPosition = Pos(",", haystack: rectangleText);
            partIndex++;
        }
        return result;
    }

    private static string RectangleToString(Rect rectangle)
    {
        return string.Concat(new string[7]
        {
            rectangle.Left.ToString(CultureInfo.InvariantCulture),
            ",",
            rectangle.Top.ToString(CultureInfo.InvariantCulture),
            ",",
            rectangle.Right.ToString(CultureInfo.InvariantCulture),
            ",",
            rectangle.Bottom.ToString(CultureInfo.InvariantCulture)
        });
    }

    private static string TransformPassword(string password)
    {
        string text = "";
        for (int i = 1; i <= password.Length; i++)
        {
            text += Cp1252.Text((byte)(((password.Length + i + 5) & 0xFF) ^ Cp1252.Byte(password[i - 1])));
        }
        return text;
    }

    private static int HexToInt(string hexText)
    {
        int result = 0;
        int digitCount = hexText.Length;
        if (digitCount > 8)
        {
            digitCount = 8;
        }
        for (int i = 0; i <= digitCount - 1; i++)
        {
            int character = Cp1252.Byte(hexText[digitCount - i - 1]);
            int digitValue = (character is not (>= 48 and <= 57)) ? ((character is not (>= 65 and <= 70)) ? (character is >= 97 and <= 102 ? (character - 97 + 10) : 0) : (character - 65 + 10)) : (character - 48);
            result |= digitValue << (i * 4);
        }
        return result;
    }

    public enum ReadWriteMode : byte
    {
        Read = 0, Write = 1
    }

    public enum CombatResolveMode : byte
    {
        Choose = 0, AlwaysFastBattle = 1, AlwaysTacticalBattle = 2
    }

    public enum MovementSpeed : byte
    {
        Normal = 0, Fast = 1, Turbo = 2
    }

    public enum Language : byte
    {
        Auto = 0, English = 1, German = 2, French = 3, Spanish = 4, Italian = 5
    }
}
