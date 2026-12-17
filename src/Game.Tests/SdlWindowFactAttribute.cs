namespace Aow.Game.Tests;

/// <summary>
/// Skips an SDL window test when the machine has no display. The reason names the missing display.
/// A display that fails to initialize still runs the test, and that failure stays a failure.
/// </summary>
public class SdlWindowFactAttribute : FactAttribute
{
    public SdlWindowFactAttribute()
    {
        if (DisplayProbe.MissingDisplayReason is string reason)
        {
            Skip = reason;
        }
    }
}

/// <summary>
/// An installed-game window test. A missing display skips it with the display reason. With a
/// display, the test skips when a shipped file it names is absent. No names means the game root
/// directory, unless the test passes main form startup and then also the files that startup opens.
/// </summary>
public sealed class InstalledSdlWindowFactAttribute : SdlWindowFactAttribute
{
    public InstalledSdlWindowFactAttribute(params string[] shipped)
        : this(mainFormStartup: false, shipped: shipped)
    {
    }

    public InstalledSdlWindowFactAttribute(bool mainFormStartup, params string[] shipped)
    {
        if (Skip is null && InstalledWindowGate.SkipReason(mainFormStartup, shipped: shipped) is string reason)
        {
            Skip = reason;
        }
    }
}

/// <summary>
/// Skips an SDL window theory when the machine has no display. The reason names the missing display.
/// A display that fails to initialize still runs the test, and that failure stays a failure.
/// </summary>
public class SdlWindowTheoryAttribute : TheoryAttribute
{
    public SdlWindowTheoryAttribute()
    {
        if (DisplayProbe.MissingDisplayReason is string reason)
        {
            Skip = reason;
        }
    }
}

/// <summary>
/// An installed-game window theory. A missing display skips every row with the display reason.
/// With a display, the test skips when a shipped file it names is absent. No names means the game
/// root directory, unless the test passes main form startup and then also the files that startup opens.
/// </summary>
public sealed class InstalledSdlWindowTheoryAttribute : SdlWindowTheoryAttribute
{
    public InstalledSdlWindowTheoryAttribute(params string[] shipped)
        : this(mainFormStartup: false, shipped: shipped)
    {
    }

    public InstalledSdlWindowTheoryAttribute(bool mainFormStartup, params string[] shipped)
    {
        if (Skip is null && InstalledWindowGate.SkipReason(mainFormStartup, shipped: shipped) is string reason)
        {
            Skip = reason;
        }
    }
}

/// <summary>The shipped files the installed window tests name, and the skip for that set.</summary>
internal static class InstalledWindowGate
{
    /// <summary>
    /// Files <c>MainForm.Create</c> opens on the headless title path with the intro skipped.
    /// The names are the GOG v1.36 disk spelling from the file log of <c>InputFaultHostTests</c>.
    /// Layout source spells some differently, and the layered file service opens those through a
    /// case-insensitive lookup. The gate uses the disk spelling so the check finds the same file
    /// on a case-sensitive volume.
    /// <c>Dict/ResStr.mld</c>, <c>Dict/Release.mld</c>, <c>Dict/AoW.mld</c>, <c>Release/General.pfs</c>
    /// and <c>Songs/TITLE.IT</c> are opened on that path and stay off this list. A missing dictionary
    /// returns from <c>MldDictionary.Open</c>. A missing general pack returns from
    /// <c>GameEngine.RegisteredVersion</c> and <c>RegisteredTo</c>. A missing song is dropped by
    /// <c>SongPlayer.SongsChanged</c>.
    /// </summary>
    internal static IReadOnlyList<string> MainFormStartupFiles { get; } =
    [
        "Images/AMShell.ILB",
        "Images/A_death.ILB",
        "Images/A_deathA.ILB",
        "Images/A_FIRE.ILB",
        "Images/A_ICE.ILB",
        "Images/A_lghtn.ILB",
        "Images/A_lghtnA.ILB",
        "Images/A_LIFE.ILB",
        "Images/A_pest.ILB",
        "Images/A_pestAn.ILB",
        "Images/BORDER.ILB",
        "Images/City1.ILB",
        "Images/City2.ILB",
        "Images/City3.ILB",
        "Images/City4.ILB",
        "Images/Combat.ILB",
        "Images/Cursors.ilb",
        "Images/Demo.ILB",
        "Images/EARTHHEX.ILB",
        "Images/Effects/Destr.ILB",
        "Images/Effects/Enchant.ILB",
        "Images/Effects/ExplBig.ILB",
        "Images/Effects/ExplSmll.ILB",
        "Images/Effects/ExplTC.ILB",
        "Images/Effects/FireLg.ILB",
        "Images/Effects/FireSm.ILB",
        "Images/Effects/FireSm2.ILB",
        "Images/Effects/Magic.ILB",
        "Images/Effects/Particle.ILB",
        "Images/Effects/PoisnCld.ILB",
        "Images/Effects/RAZRAC.ILB",
        "Images/Effects/SolarFl.ilb",
        "Images/Effects/Storm1.ILB",
        "Images/Effects/Swarm.ILB",
        "Images/Effects/Swrath.ILB",
        "Images/Effects/TwinkGr.ILB",
        "Images/Epl_cas2.ILB",
        "Images/Epl_casr.ILB",
        "Images/Epl_dng2.ILB",
        "Images/EPL_MONS.ILB",
        "Images/Epl_zig.ILB",
        "Images/Flags.ilb",
        "Images/General.ilb",
        "Images/GNDUHOLY.ILB",
        "Images/GND_HOLY.ILB",
        "Images/GND_POIS.ILB",
        "Images/HEXTRANS.ILB",
        "Images/IceHex.ILB",
        "Images/Misc_Obj.ILB",
        "Images/Mountain/MOUNTAIN.ILB",
        "Images/Mountain/WL_VOLCL.ILB",
        "Images/Mountain/WL_VOLCS.ILB",
        "Images/PAD1.ILB",
        "Images/PAD2.ILB",
        "Images/PAD3.ILB",
        "Images/PAD4.ILB",
        "Images/Pro_Fire.ILB",
        "Images/PRO_GROV.ILB",
        "Images/Pro_syrd.ILB",
        "Images/ROCKHEX.ILB",
        "Images/SMOKE.ILB",
        "Images/SpellIcn.ILB",
        "Images/Str_aren.ILB",
        "Images/Str_bldg.ILB",
        "Images/Str_blds.ILB",
        "Images/Str_cave.ILB",
        "Images/Str_elvc.ILB",
        "Images/STR_FARM.ILB",
        "Images/Str_mine.ILB",
        "Images/Str_node.ILB",
        "Images/Str_nrck.ILB",
        "Images/Str_rf.ILB",
        "Images/Str_sant.ILB",
        "Images/Str_signs.ILB",
        "Images/STR_SOL.ILB",
        "Images/STR_TELE.ILB",
        "Images/Str_towr.ILB",
        "Images/Str_wtwr.ILB",
        "Images/TCombat/Base_hex/CTransHx.ILB",
        "Images/TCombat/Base_hex/H_De.ILB",
        "Images/TCombat/Base_hex/H_DeDr.ILB",
        "Images/TCombat/Base_hex/H_Dr.ILB",
        "Images/TCombat/Base_hex/H_Earth.ILB",
        "Images/TCombat/Base_hex/H_Gr.ILB",
        "Images/TCombat/Base_hex/H_GrDr.ILB",
        "Images/TCombat/Base_hex/H_La.ILB",
        "Images/TCombat/Base_hex/H_Sn.ILB",
        "Images/TCombat/Base_hex/H_SnDr.ILB",
        "Images/TCombat/Base_hex/H_St.ILB",
        "Images/TCombat/Base_hex/H_StDr.ILB",
        "Images/TCombat/Base_hex/H_ugIc.ILB",
        "Images/TCombat/Base_hex/H_ugWa.ILB",
        "Images/TCombat/Base_hex/H_Wl.ILB",
        "Images/TCombat/Base_hex/H_WlDr.ILB",
        "Images/TCombat/City/cgr_wpad.ILB",
        "Images/TCombat/City/c_Swall1.ILB",
        "Images/TCombat/City/c_Swall2.ILB",
        "Images/TCombat/City/c_Swall3.ILB",
        "Images/TCombat/City/c_tile.ILB",
        "Images/TCombat/City/c_Wwall1.ILB",
        "Images/TCombat/City/c_Wwall2.ILB",
        "Images/TCombat/City/c_Wwall3.ILB",
        "Images/TCombat/City/zc_Azr.ILB",
        "Images/TCombat/City/zc_DElf.ILB",
        "Images/TCombat/City/zc_Dwrf.ILB",
        "Images/TCombat/City/zc_Elf.ILB",
        "Images/TCombat/City/zc_Evil.ILB",
        "Images/TCombat/City/zc_Frost.ILB",
        "Images/TCombat/City/zc_Gen.ILB",
        "Images/TCombat/City/zc_Gob.ILB",
        "Images/TCombat/City/zc_Half.ILB",
        "Images/TCombat/City/zc_High.ILB",
        "Images/TCombat/City/zc_Humn.ILB",
        "Images/TCombat/City/zc_Liz.ILB",
        "Images/TCombat/City/zc_Neutr.ILB",
        "Images/TCombat/City/zc_Neutr2.ILB",
        "Images/TCombat/City/zc_Orc.ILB",
        "Images/TCombat/City/zc_Und.ILB",
        "Images/TCombat/De/zde_bone.ILB",
        "Images/TCombat/De/zde_brk.ILB",
        "Images/TCombat/De/zde_cact.ILB",
        "Images/TCombat/De/zde_crops.ILB",
        "Images/TCombat/De/zde_dtree.ILB",
        "Images/TCombat/De/zde_hill.ILB",
        "Images/TCombat/De/zde_srk.ILB",
        "Images/TCombat/De/zde_ston.ILB",
        "Images/TCombat/De/zde_tree.ILB",
        "Images/TCombat/Expl/cr_floor.ILB",
        "Images/TCombat/Expl/cr_obj.ILB",
        "Images/TCombat/Expl/cr_wall.ILB",
        "Images/TCombat/Expl/drk_floor.ILB",
        "Images/TCombat/Expl/drk_obj.ILB",
        "Images/TCombat/Expl/drk_wall.ILB",
        "Images/TCombat/Expl/dung_obj.ILB",
        "Images/TCombat/Expl/ml_wall.ILB",
        "Images/TCombat/Expl/Torch.ILB",
        "Images/TCombat/Expl/zig_floor.ILB",
        "Images/TCombat/Expl/zig_obj.ILB",
        "Images/TCombat/Expl/zig_wall.ILB",
        "Images/TCombat/Gr/zgr_bone.ILB",
        "Images/TCombat/Gr/zgr_brk.ILB",
        "Images/TCombat/Gr/zgr_crop.ILB",
        "Images/TCombat/Gr/zgr_dtree.ILB",
        "Images/TCombat/Gr/zgr_flwr.ILB",
        "Images/TCombat/Gr/zgr_hill.ILB",
        "Images/TCombat/Gr/zgr_Pine.ILB",
        "Images/TCombat/Gr/zgr_shdw.ILB",
        "Images/TCombat/Gr/zgr_shrb.ILB",
        "Images/TCombat/Gr/zgr_srk.ILB",
        "Images/TCombat/Gr/zgr_srkS.ILB",
        "Images/TCombat/Gr/zgr_ston.ILB",
        "Images/TCombat/Gr/zgr_toad.ILB",
        "Images/TCombat/Gr/zgr_Tre.ILB",
        "Images/TCombat/Gr/zgr_Wllw.ILB",
        "Images/TCombat/Misc.ILB",
        "Images/TCombat/Objects/Arrow.ILB",
        "Images/TCombat/Objects/Balls.ILB",
        "Images/TCombat/Objects/BFBig1.ILB",
        "Images/TCombat/Objects/BFMed1.ILB",
        "Images/TCombat/Objects/BFSml1.ILB",
        "Images/TCombat/Objects/BHBig1.ILB",
        "Images/TCombat/Objects/BHMed1.ILB",
        "Images/TCombat/Objects/BHSml1.ILB",
        "Images/TCombat/Objects/Bolts.ILB",
        "Images/TCombat/Objects/GndBlood.ILB",
        "Images/TCombat/Objects/SEffect.ILB",
        "Images/TCombat/Sn/zsn_bone.ILB",
        "Images/TCombat/Sn/zsn_brk.ILB",
        "Images/TCombat/Sn/zsn_crops.ILB",
        "Images/TCombat/Sn/zsn_dtree.ILB",
        "Images/TCombat/Sn/zsn_hill.ILB",
        "Images/TCombat/Sn/zsn_lveg.ILB",
        "Images/TCombat/Sn/zsn_pine.ILB",
        "Images/TCombat/Sn/zsn_shrb.ILB",
        "Images/TCombat/Sn/zsn_srk.ILB",
        "Images/TCombat/Sn/zsn_ston.ILB",
        "Images/TCombat/St/zst_bone.ILB",
        "Images/TCombat/St/zst_brk.ILB",
        "Images/TCombat/St/zst_crops.ILB",
        "Images/TCombat/St/zst_dtree.ILB",
        "Images/TCombat/St/zst_hill.ILB",
        "Images/TCombat/St/zst_lveg.ILB",
        "Images/TCombat/St/zst_shrb.ILB",
        "Images/TCombat/St/zst_srk.ILB",
        "Images/TCombat/St/zst_ston.ILB",
        "Images/TCombat/St/zst_tree.ILB",
        "Images/TCombat/Struct/zs_bg.ILB",
        "Images/TCombat/Struct/zs_brdge.ILB",
        "Images/TCombat/Struct/zs_fhole.ILB",
        "Images/TCombat/Struct/zs_grove.ILB",
        "Images/TCombat/Struct/zs_inn.ILB",
        "Images/TCombat/Struct/zs_mine.ILB",
        "Images/TCombat/Struct/zs_water.ilb",
        "Images/TCombat/TCAnim.ILB",
        "Images/TCombat/Ug/zug_bone.ILB",
        "Images/TCombat/Ug/zug_brk.ILB",
        "Images/TCombat/Ug/zug_crop.ILB",
        "Images/TCombat/Ug/zug_lveg.ILB",
        "Images/TCombat/Ug/zug_srk.ILB",
        "Images/TCombat/Ug/zug_ston.ILB",
        "Images/TCombat/Ug/zug_toad.ILB",
        "Images/TCombat/Wl/zwl_bone.ILB",
        "Images/TCombat/Wl/zwl_brk.ILB",
        "Images/TCombat/Wl/zwl_dtree.ILB",
        "Images/TCombat/Wl/zwl_grave.ILB",
        "Images/TCombat/Wl/zwl_hill.ILB",
        "Images/TCombat/Wl/zwl_lveg.ILB",
        "Images/TCombat/Wl/zwl_shrb.ILB",
        "Images/TCombat/Wl/zwl_srk.ILB",
        "Images/TCombat/Wl/zwl_ston.ILB",
        "Images/TCombat/Wl/zwl_tree.ILB",
        "Images/tcunits.ILB",
        "Images/UNITS/Liz/LIZWR.ILB",
        "Images/WaterAnm.ILB",
        "Images/Waterhex.ILB",
        "Int/AudioImg.ILB",
        "Int/Celtdeco.ilb",
        "Int/DragMenu.ILB",
        "Int/EventIcn.ILB",
        "Int/FCWin.ILB",
        "Int/Fonts/Age10.ILB",
        "Int/Fonts/Age10b.ILB",
        "Int/Fonts/Age10bs.ILB",
        "Int/Fonts/Age10LB.ILB",
        "Int/Fonts/Age10s.ILB",
        "Int/Fonts/Age10tb.ILB",
        "Int/Fonts/Age14G.ILB",
        "Int/Fonts/Age15BlBr.ILB",
        "Int/Fonts/Age15WhGr.ILB",
        "Int/Fonts/Age16s.ILB",
        "Int/Fonts/Age8.ILB",
        "Int/Fonts/Age8s.ILB",
        "Int/GenericB.ILB",
        "Int/GenericE.ILB",
        "Int/GenericF.ILB",
        "Int/GenericI.ILB",
        "Int/GenericS.ilb",
        "Int/GenericT.ilb",
        "Int/IconMove.ILB",
        "Int/Icons.ILB",
        "Int/LBIcon.ILB",
        "Int/Menus.ILB",
        "Int/MiscArt.ILB",
        "Int/ProdIcon.ILB",
        "Int/ProdWin.ILB",
        "Int/ScanFog.ilb",
        "Int/ScanHiLi.ilb",
        "Int/ScanObj.ilb",
        "Int/ScanTile.ilb",
        "Int/ScanWin.ilb",
        "Int/Scenes/BookWin.ILB",
        "Int/Scenes/CityWin.ILB",
        "Int/Scenes/CTrans.ILB",
        "Int/Scenes/EndScene.ILB",
        "Int/Scenes/FactionS.ILB",
        "Int/Scenes/PlyrIcns.ILB",
        "Int/Scenes/PyreFrm.ILB",
        "Int/Scenes/RelFr.ILB",
        "Int/Scenes/title.ilb",
        "Int/Scenes/TitleM.ILB",
        "Int/Scenes/Victory.ILB",
        "Int/Scenes/WMBackg.ILB",
        "Int/ShieldsM.ILB",
        "Int/TBTurnBt.ILB",
        "Int/TBWin.ILB",
        "Int/UnitBgs.ILB",
        "Int/Units.ILB",
        "Int/UnitWin.ILB",
        "Int/WinTIcon.ilb",
        "Release/Ability.pfs",
        "Release/comb_res.pfs",
        "Release/FACERES.PFS",
        "Release/HEROES.PFS",
        "Release/HERORES.PFS",
        "Release/ITEMGFX.PFS",
        "Release/ITEMS.PFS",
        "Release/Release.hss",
        "Release/Spells.pfs",
        "Release/TEXT.pfs",
        "Release/Unitgfx.pfs",
        "Release/Unitres.pfs",
    ];

    internal static string? SkipReason(bool mainFormStartup, IReadOnlyList<string> shipped)
    {
        IReadOnlyList<string> files = mainFormStartup ? [.. MainFormStartupFiles, .. shipped] : shipped;
        return InstalledContent.Missing(
            InstalledSave.ConfiguredRoot,
            shipped: files,
            savesDirectory: null,
            playedSaveName: null,
            requireGameRoot: true);
    }
}

/// <summary>
/// A fact that calls <c>MainForm.Create</c> on the headless title path. The skip names each file
/// that call opens when a missing file fails the call.
/// </summary>
public sealed class InstalledCreateFactAttribute : FactAttribute
{
    public InstalledCreateFactAttribute()
    {
        if (InstalledWindowGate.SkipReason(mainFormStartup: true, shipped: []) is string reason)
        {
            Skip = reason;
        }
    }
}
