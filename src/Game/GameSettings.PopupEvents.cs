
namespace Aow.Game;

public sealed partial class GameSettings
{
    public WindowPopupEvents GetClassicWindowPopupEvents()
    {
        byte image = 0xff;
        Bytes("General", name: "Classic Window Popup Events", buffer: Rtl.Bytes.Of(ref image), byteCount: 1, mode: ReadWriteMode.Read);
        return (WindowPopupEvents)image;
    }

    public void SetClassicWindowPopupEvents(WindowPopupEvents popupEvents)
    {
        byte image = (byte)popupEvents;
        Bytes("General", name: "Classic Window Popup Events", buffer: Rtl.Bytes.Of(ref image), byteCount: 1, mode: ReadWriteMode.Write);
    }

    public WindowPopupEvents GetSimultaneousWindowPopupEvents()
    {
        byte image = 0xef;
        Bytes("General", name: "Simultaneous Window Popup Events", buffer: Rtl.Bytes.Of(ref image), byteCount: 1, mode: ReadWriteMode.Read);
        return (WindowPopupEvents)image;
    }

    public void SetSimultaneousWindowPopupEvents(WindowPopupEvents popupEvents)
    {
        byte image = (byte)popupEvents;
        Bytes("General", name: "Simultaneous Window Popup Events", buffer: Rtl.Bytes.Of(ref image), byteCount: 1, mode: ReadWriteMode.Write);
    }
}
