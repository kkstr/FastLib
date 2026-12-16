Attribute VB_Name = "ProfileGenerator"
'===============================================================================
' ProfileGenerator - SolidWorks VBA macro
'
' Makes weldment profiles (.SLDLFP library feature parts) for the Structural
' Member tool, in the folder layout SOLIDWORKS reads:
'     <profiles folder>\<Standard>\<Type>\<Size>.SLDLFP
'
' Catalogue (sizes in CatalogText, at the end of this module):
'   Australia (AS/NZS) - CHS / SHS / RHS (AS/NZS 1163), pipe (AS 1074), UB, UC,
'       TFB, BT / CT tees, PFC, EA, UA, bars (AS/NZS 3679.1), DuraGal-type
'       cold-formed angles and channels, C and Z purlins (Lysaght-type), strut
'       channel, timber MGP10 / F17, LVL, glulam, I-joists, ducting round /
'       rectangular / flat oval
'   Europe (EN) - CHS / SHS / RHS (EN 10219), pipe (EN 10255), IPE, IPN, HEA,
'       HEB, HEM, UPN, UPE (EN 10365), L (EN 10056-1), cold-formed L / C
'       (EN 10162), strut channel, bars, timber C24 / CLS, LVL, glulam,
'       I-joists, ducting
'   USA (AISC / ASME) - HSS (A500), pipe Sch 40 / 80, W, WT, C, L, strut,
'       bars, lumber, LVL, glulam, I-joists, ducting (SMACNA gauges)
'   Aluminium - round / square / rectangular tube, angle, channel, flat bar,
'       T-slot framing 20 / 30 / 40 / 45 series (simplified outline)
'   Your own sizes and types can be added from a CSV file (see LoadCSV); the
'   built-in catalogue can be exported to CSV as a template.
'
' Values are nominal catalogue dimensions. Corner radii of hollow sections
' follow each standard's rule; root / toe radii of angles and US channels,
' TFB flange thicknesses (fitted to the published area and Ix), purlin and
' strut bend radii, duct wall gauges and timber edge radii are typical
' values. Every value can be changed in the window (the part is then marked
' CUSTOM), so any size not in the list can be made too. Check critical values
' against your supplier.
'
' Each profile: one closed sketch on the Front Plane, origin at the centre of
' the bounding box, with sketch points for pierce points at the corners and
' mid-sides of the bounding box, the centroid and the shear centre. Custom
' properties (Description, Standard, Grade, dimensions, area, mass per metre,
' Ix Iy Zx Zy rx ry and principal values where they differ) carry into the
' weldment cut list. Ducts can have an insulation layer: the outline is then
' the outside of the insulation and the duct wall is construction geometry.
'
' Options: one file per type with the sizes as configurations (experimental),
' and a test that inserts each saved profile as a structural member in a
' scratch part and reports any that fail.
'
' Point SOLIDWORKS at the folder you save into: Tools > Options > File
' Locations > Weldment Profiles (add the folder you chose as the output folder).
'
' User interface: the ProfileForm UserForm (paste ProfileForm_code.txt into a
' UserForm named ProfileForm).
'===============================================================================
Option Explicit

Private Const MM As Double = 0.001          ' API works in metres
Private Const PI As Double = 3.14159265358979
Private Const IN_MM As Double = 25.4
Private Const STEEL_DENSITY As Double = 7850  ' kg/m3
Private Const APP_TITLE As String = "Profile Generator"
Private Const REG_APP As String = "ProfileGenerator"

' One profile, values in mm (slope in %)
Private Type PSpec
    ti As Integer        ' type index into the catalogue
    si As Integer        ' size index (-1 = none)
    shape As String
    label As String
    fileName As String
    keys As Variant      ' value names, in shape order
    v(9) As Double       ' values (mm)
    nv As Integer
    grade As String
    custom As Boolean
End Type

Private swApp As Object
Private gStep As String
Private gFirstErr As String
Private gTemplate As String
Private gChoice As Variant
Private gSubmitted As Boolean
Private gOverwrite As Boolean
Private gBatchGrade As String   ' grade chosen for the selected type (batch)
Private gConfig As Boolean      ' batch: one file per type, sizes as configurations
Private gTest As Boolean        ' test each saved profile as a structural member
Private gScKind As Integer      ' shear centre of the last outline (see Loops)
Private gScX As Double
Private gScY As Double
Private gCsvReport As String    ' result of the last CSV load
Private gTestFail As Long
Private gTestFirst As String

' Catalogue, loaded once
Private gLoaded As Boolean
Private gHdr() As Variant          ' per type: key, region, label, folder, std, grade, shape, unit, prefix
Private gSizes() As Variant        ' per type: array of "label~file~values"
Private gNT As Integer

'===============================================================================
' Entry point
'===============================================================================
Sub main()
    Dim frm As Object, errText As String
    Set swApp = Application.SldWorks
    gTemplate = "": gSubmitted = False: gOverwrite = False
    LoadCatalog

    On Error Resume Next
    Set frm = VBA.UserForms.Add("ProfileForm")
    If Err.Number <> 0 Then errText = Err.Description
    On Error GoTo 0
    If frm Is Nothing Then
        MsgBox "The Profile Generator window couldn't open." & vbCrLf & errText & vbCrLf & vbCrLf & _
               "Insert a UserForm named ProfileForm in this macro and paste the code from " & _
               "ProfileForm_code.txt into it.", vbExclamation, APP_TITLE
        Exit Sub
    End If
    frm.Show
    On Error Resume Next
    Unload frm
    On Error GoTo 0
    If gSubmitted Then RunChoice gChoice
End Sub

'===============================================================================
' Catalogue
'===============================================================================
Private Sub LoadCatalog()
    Dim lines As Variant, i As Long, ln As String, cur As String, n As Integer
    If gLoaded Then Exit Sub
    lines = Split(CatalogText(), vbLf)
    ReDim gHdr(0): ReDim gSizes(0)
    n = -1
    For i = 0 To UBound(lines)
        ln = lines(i)
        If Left(ln, 1) = "#" Then
            If n >= 0 Then gSizes(n) = SplitList(cur)
            n = n + 1
            ReDim Preserve gHdr(n): ReDim Preserve gSizes(n)
            gHdr(n) = Split(Mid(ln, 2), "|")
            cur = ""
        ElseIf ln <> "" Then
            cur = cur & IIf(cur = "", "", vbTab) & ln
        End If
    Next i
    If n >= 0 Then gSizes(n) = SplitList(cur)
    gNT = n + 1
    gLoaded = True
    LoadCSV GetSetting(REG_APP, "Paths", "ExtraCSV", "")
End Sub

Private Function SplitList(ByVal s As String) As Variant
    If s = "" Then SplitList = Array() Else SplitList = Split(s, vbTab)
End Function

' Header fields: key region label folder std grade shape unit prefix
Private Function Hdr(ByVal ti As Integer, ByVal f As String) As String
    Dim i As Integer
    Select Case f
        Case "key": i = 0
        Case "region": i = 1
        Case "label": i = 2
        Case "folder": i = 3
        Case "std": i = 4
        Case "grade": i = 5
        Case "shape": i = 6
        Case "unit": i = 7
        Case Else: i = 8
    End Select
    Hdr = gHdr(ti)(i)
End Function

' Folder for a region (standard folder in the weldment profiles tree)
Private Function RegionFolder(ByVal region As String) As String
    Select Case region
        Case "Australia (AS/NZS)": RegionFolder = "AS-NZS"
        Case "Europe (EN)": RegionFolder = "EN"
        Case "USA (AISC / ASME)": RegionFolder = "US"
        Case Else
            If Left(region, 9) = "Aluminium" Then RegionFolder = "Aluminium" Else RegionFolder = SafeName(region)
    End Select
End Function

Private Function UnitFactor(ByVal ti As Integer) As Double
    If Hdr(ti, "unit") = "in" Then UnitFactor = IN_MM Else UnitFactor = 1
End Function

' Value names per shape, in catalogue order
Private Function ShapeKeys(ByVal shape As String) As Variant
    Select Case shape
        Case "CHS": ShapeKeys = Split("OD t", " ")
        Case "DUCTC": ShapeKeys = Split("OD t ins", " ")
        Case "RHS": ShapeKeys = Split("B H t ro ri", " ")
        Case "I": ShapeKeys = Split("d bf tf tw r1", " ")
        Case "IT": ShapeKeys = Split("d bf tf tw r1 r2 slope", " ")
        Case "C": ShapeKeys = Split("d bf tf tw r1 r2 slope", " ")
        Case "T": ShapeKeys = Split("d bf tf tw r1", " ")
        Case "L": ShapeKeys = Split("a b t r1 r2", " ")
        Case "LCF": ShapeKeys = Split("a b t ri", " ")
        Case "CCF": ShapeKeys = Split("d bf t ri", " ")
        Case "LC": ShapeKeys = Split("D B L t ri", " ")
        Case "LZ": ShapeKeys = Split("D E F L t ri", " ")
        Case "STRUT", "STRUT2": ShapeKeys = Split("W H t slot lip ri", " ")
        Case "TSLOT": ShapeKeys = Split("W H mod slot lip uw sd bore r", " ")
        Case "FLAT": ShapeKeys = Split("b t", " ")
        Case "RBAR": ShapeKeys = Split("d", " ")
        Case "SBAR": ShapeKeys = Split("a", " ")
        Case "TIMBER": ShapeKeys = Split("b d r", " ")
        Case "DUCTR": ShapeKeys = Split("W H t ri ins", " ")
        Case "DUCTO": ShapeKeys = Split("W H t ins", " ")
        Case Else: ShapeKeys = Array()
    End Select
End Function

' Every shape the macro can draw (also checked for CSV types)
Private Function ShapeOK(ByVal shape As String) As Boolean
    ShapeOK = (UBound(ShapeKeys(shape)) >= 0)
End Function

Private Function KeyLabel(ByVal shape As String, ByVal key As String) As String
    Select Case key
        Case "OD": KeyLabel = "Outside diameter"
        Case "t": KeyLabel = IIf(InStr("|FLAT|L|LCF|CCF|LC|LZ|STRUT|STRUT2|", "|" & shape & "|") > 0, _
                                 "Thickness t", "Wall thickness t")
        Case "B": KeyLabel = IIf(shape = "LC", "Flange width B", "Width B")
        Case "H": KeyLabel = IIf(shape = "STRUT2", "Depth H (one channel)", "Depth H")
        Case "W": KeyLabel = "Width W"
        Case "D": KeyLabel = "Depth D"
        Case "E": KeyLabel = "Wide flange E"
        Case "F": KeyLabel = "Narrow flange F"
        Case "L": KeyLabel = "Lip L"
        Case "ro": KeyLabel = "Outside corner radius"
        Case "ri": KeyLabel = IIf(shape = "DUCTR" Or shape = "RHS", "Inside corner radius", "Inside bend radius")
        Case "d": KeyLabel = IIf(shape = "RBAR", "Diameter d", "Depth d")
        Case "bf": KeyLabel = "Flange width bf"
        Case "tf": KeyLabel = "Flange thickness tf"
        Case "tw": KeyLabel = IIf(shape = "T", "Stem thickness tw", "Web thickness tw")
        Case "r1": KeyLabel = "Root radius r1"
        Case "r2": KeyLabel = "Toe radius r2"
        Case "slope": KeyLabel = "Inner flange slope (%)"
        Case "a": KeyLabel = IIf(shape = "SBAR", "Size a", "Leg a (vertical)")
        Case "b": KeyLabel = IIf(shape = "L" Or shape = "LCF", "Leg b (horizontal)", _
                                 IIf(shape = "TIMBER", "Thickness b", "Width b"))
        Case "r": KeyLabel = IIf(shape = "TSLOT", "Corner radius r", "Edge radius r")
        Case "slot": KeyLabel = "Slot opening"
        Case "lip": KeyLabel = IIf(shape = "TSLOT", "Slot lip thickness", "Lip depth")
        Case "mod": KeyLabel = "Module (slot pitch)"
        Case "uw": KeyLabel = "Slot undercut width"
        Case "sd": KeyLabel = "Slot depth"
        Case "bore": KeyLabel = "Centre bore"
        Case "ins": KeyLabel = "Insulation thickness"
    End Select
End Function

' Fills a spec from a catalogue size (values converted to mm)
Private Function GetSpec(ByVal ti As Integer, ByVal si As Integer, sp As PSpec) As Boolean
    Dim parts As Variant, vals As Variant, i As Integer, f As Double, blank As PSpec
    sp = blank
    If ti < 0 Or ti >= gNT Then Exit Function
    If si < 0 Or si > UBound(gSizes(ti)) Then Exit Function
    parts = Split(gSizes(ti)(si), "~")
    vals = Split(parts(2), ",")
    sp.ti = ti: sp.si = si
    sp.shape = Hdr(ti, "shape")
    sp.label = parts(0): sp.fileName = parts(1)
    sp.keys = ShapeKeys(sp.shape)
    sp.nv = UBound(sp.keys) + 1
    f = UnitFactor(ti)
    For i = 0 To sp.nv - 1
        If i <= UBound(vals) Then sp.v(i) = Val(vals(i)) Else sp.v(i) = 0
        If sp.keys(i) <> "slope" Then sp.v(i) = sp.v(i) * f
    Next i
    sp.grade = Hdr(ti, "grade")
    GetSpec = True
End Function

Private Function KeyIndex(sp As PSpec, ByVal key As String) As Integer
    Dim i As Integer
    KeyIndex = -1
    For i = 0 To sp.nv - 1
        If sp.keys(i) = key Then KeyIndex = i: Exit Function
    Next i
End Function

Private Function Dv(sp As PSpec, ByVal key As String) As Double
    Dim i As Integer
    i = KeyIndex(sp, key)
    If i >= 0 Then Dv = sp.v(i)
End Function

'===============================================================================
' Choice array (from the form):
'   0 type index, 1 size index, 2 mode (1 single, 2 batch),
'   3 batch scope (1 this type, 2 this region, 3 everything),
'   4 profiles folder, 5 offer to save (Boolean), 6 batch: replace existing,
'   7 part template, 8 file name (single), 9 grade, 10 keys, 11 values
'   (values in the type's unit, as shown in the window)
'===============================================================================
Private Sub RunChoice(ch As Variant)
    Dim sp As PSpec
    If Not ApplyChoice(ch, sp) Then Exit Sub
    If ch(2) = 2 Then
        gBatchGrade = sp.grade
        RunBatch sp.ti, CInt(ch(3)), CStr(ch(4))
    Else
        BuildSingle sp, IIf(ch(5), CStr(ch(4)), ""), CStr(ch(8))
    End If
End Sub

Private Function ApplyChoice(ch As Variant, sp As PSpec) As Boolean
    Dim keys As Variant, vals As Variant, i As Integer, k As Integer, f As Double, tpl As String
    Dim std As PSpec
    LoadCatalog
    If Not GetSpec(CInt(ch(0)), CInt(ch(1)), sp) Then Exit Function
    std = sp
    gOverwrite = CBool(ch(6))
    tpl = Trim(Replace(CStr(ch(7)), Chr(34), ""))
    If TemplateOK(tpl) Then gTemplate = tpl
    If Trim(CStr(ch(9))) <> "" Then sp.grade = Trim(CStr(ch(9)))
    f = UnitFactor(sp.ti)
    keys = ch(10): vals = ch(11)
    If IsArray(keys) Then
        For i = LBound(keys) To UBound(keys)
            k = KeyIndex(sp, CStr(keys(i)))
            If k >= 0 Then sp.v(k) = CDbl(vals(i)) * IIf(keys(i) = "slope", 1, f)
        Next i
    End If
    sp.custom = False
    For i = 0 To sp.nv - 1
        If sp.keys(i) <> "ins" And Abs(sp.v(i) - std.v(i)) > 0.0005 Then sp.custom = True
    Next i
    If UBound(ch) >= 13 Then gConfig = CBool(ch(12)): gTest = CBool(ch(13))
    ApplyChoice = True
End Function

'===============================================================================
' Shape outlines (mm). Each shape is drawn in its own convenient position and
' then moved so the centre of its bounding box is the origin.
' A loop is Array("C", radius, cx, cy) or Array("P", xs(), ys(), radii()) - a
' polygon whose corners get tangent arcs (radius 0 = sharp). "XC" / "XP" are
' the same as construction geometry (the duct wall inside insulation). The
' first solid loop is the outside; every other solid loop is a hole.
' Side effect: gScKind / gScX / gScY = the shear centre (0 = at the centroid,
' 1 = the point given, -1 = not worked out for this shape).
'===============================================================================
Private Function Loops(sp As PSpec, Optional ByVal withIns As Boolean = True) As Collection
    Dim c As Collection, k As Integer, lp As Variant, x0 As Double, x1 As Double, y0 As Double, y1 As Double
    Dim cx As Double, cy As Double, i As Integer, xs() As Double, ys() As Double, out As New Collection
    Set c = RawLoops(sp, withIns)
    x0 = 1E+30: y0 = 1E+30: x1 = -1E+30: y1 = -1E+30
    For k = 1 To c.Count
        lp = c(k)
        If Right(lp(0), 1) = "C" Then
            If lp(2) - lp(1) < x0 Then x0 = lp(2) - lp(1)
            If lp(2) + lp(1) > x1 Then x1 = lp(2) + lp(1)
            If lp(3) - lp(1) < y0 Then y0 = lp(3) - lp(1)
            If lp(3) + lp(1) > y1 Then y1 = lp(3) + lp(1)
        Else
            xs = lp(1): ys = lp(2)
            For i = 0 To UBound(xs)
                If xs(i) < x0 Then x0 = xs(i)
                If xs(i) > x1 Then x1 = xs(i)
                If ys(i) < y0 Then y0 = ys(i)
                If ys(i) > y1 Then y1 = ys(i)
            Next i
        End If
    Next k
    cx = (x0 + x1) / 2: cy = (y0 + y1) / 2
    For k = 1 To c.Count
        lp = c(k)
        If Right(lp(0), 1) = "C" Then
            out.Add Array(lp(0), lp(1), lp(2) - cx, lp(3) - cy)
        Else
            xs = lp(1): ys = lp(2)
            For i = 0 To UBound(xs)
                xs(i) = xs(i) - cx: ys(i) = ys(i) - cy
            Next i
            out.Add Array(lp(0), xs, ys, lp(3))
        End If
    Next k
    gScX = gScX - cx: gScY = gScY - cy
    Set Loops = out
End Function

Private Function RawLoops(sp As PSpec, ByVal withIns As Boolean) As Collection
    Dim c As New Collection, d As Double, bf As Double, tf As Double, tw As Double, r1 As Double, r2 As Double
    Dim x0 As Double, xw As Double, xt As Double, xm As Double, s As Double, yt As Double, yw As Double
    Dim a As Double, b As Double, t As Double, y0 As Double, ri As Double, ro As Double, ins As Double
    Dim W As Double, Ht As Double, L As Double, e As Double, f As Double, hh As Double, cc As Double
    Dim xs1 As Double, xs2 As Double, ux As Variant, uy As Variant, ur As Variant, i As Integer, n As Integer
    Dim px() As Double, py() As Double, pr() As Double
    gScKind = 0: gScX = 0: gScY = 0
    t = Dv(sp, "t"): ri = Dv(sp, "ri"): ro = ri + t
    If withIns Then ins = Dv(sp, "ins")
    Select Case sp.shape
        Case "CHS", "DUCTC"
            If ins > 0 Then
                c.Add Array("C", Dv(sp, "OD") / 2 + ins, 0#, 0#)
                c.Add Array("C", Dv(sp, "OD") / 2 - t, 0#, 0#)
                c.Add Array("XC", Dv(sp, "OD") / 2, 0#, 0#)
            Else
                c.Add Array("C", Dv(sp, "OD") / 2, 0#, 0#)
                c.Add Array("C", Dv(sp, "OD") / 2 - t, 0#, 0#)
            End If
        Case "RBAR"
            c.Add Array("C", Dv(sp, "d") / 2, 0#, 0#)
        Case "RHS"
            c.Add RectLoop(Dv(sp, "B"), Dv(sp, "H"), Dv(sp, "ro"))
            c.Add RectLoop(Dv(sp, "B") - 2 * t, Dv(sp, "H") - 2 * t, Dv(sp, "ri"))
        Case "DUCTR", "DUCTO"
            W = Dv(sp, "W"): Ht = Dv(sp, "H")
            If sp.shape = "DUCTO" Then ri = Ht / 2 - t: ro = Ht / 2
            c.Add RectLoop(W + 2 * ins, Ht + 2 * ins, ro + ins)
            c.Add RectLoop(W - 2 * t, Ht - 2 * t, ri)
            If ins > 0 Then Set c = InsWall(c, W, Ht, ro)
        Case "FLAT"
            c.Add RectLoop(Dv(sp, "b"), Dv(sp, "t"), 0)
        Case "SBAR"
            c.Add RectLoop(Dv(sp, "a"), Dv(sp, "a"), 0)
        Case "TIMBER"
            c.Add RectLoop(Dv(sp, "b"), Dv(sp, "d"), Dv(sp, "r"))
        Case "I", "IT"
            ' IT: tapered flanges, inner face at "slope" %, tf measured a quarter
            ' of the flange outstand from the web face (as the standards define it)
            d = Dv(sp, "d") / 2: bf = Dv(sp, "bf") / 2: tf = Dv(sp, "tf"): tw = Dv(sp, "tw") / 2
            r1 = Dv(sp, "r1"): r2 = Dv(sp, "r2"): s = Dv(sp, "slope") / 100
            xm = tw + (bf - tw) / 2
            yw = -d + tf + s * (xm - tw): yt = -d + tf - s * (bf - xm)
            c.Add Poly(Array(-bf, bf, bf, tw, tw, bf, bf, -bf, -bf, -tw, -tw, -bf), _
                       Array(-d, -d, yt, yw, -yw, -yt, d, d, -yt, -yw, yw, yt), _
                       Array(0, 0, r2, r1, r1, r2, 0, 0, r2, r1, r1, r2))
        Case "T"
            ' Flange on top, stem down
            d = Dv(sp, "d"): bf = Dv(sp, "bf") / 2: tf = Dv(sp, "tf"): tw = Dv(sp, "tw") / 2: r1 = Dv(sp, "r1")
            c.Add Poly(Array(-bf, bf, bf, tw, tw, -tw, -tw, -bf), _
                       Array(d, d, d - tf, d - tf, 0, 0, d - tf, d - tf), _
                       Array(0, 0, 0, r1, 0, 0, r1, 0))
            gScKind = 1: gScX = 0: gScY = d - tf / 2
        Case "C"
            ' Back of the web at the left. Tapered flanges: inner face slopes at
            ' "slope" % and tf is measured at half the flange width; 0 % = parallel.
            d = Dv(sp, "d") / 2: bf = Dv(sp, "bf"): tf = Dv(sp, "tf"): tw = Dv(sp, "tw")
            r1 = Dv(sp, "r1"): r2 = Dv(sp, "r2"): s = Dv(sp, "slope") / 100
            x0 = -bf / 2: xw = x0 + tw: xt = bf / 2: xm = 0
            yw = -d + tf + s * (xm - xw)
            yt = -d + tf - s * (xt - xm)
            c.Add Poly(Array(x0, xt, xt, xw, xw, xt, xt, x0), _
                       Array(-d, -d, yt, yw, -yw, -yt, d, d), _
                       Array(0, 0, r2, r1, r1, r2, 0, 0))
            b = bf - tw / 2: hh = 2 * d - tf
            gScKind = 1: gScX = x0 + tw / 2 - 3 * b * b * tf / (6 * b * tf + hh * tw): gScY = 0
        Case "CCF"
            ' Cold-formed channel: web at the left, flanges to the right
            d = Dv(sp, "d"): bf = Dv(sp, "bf")
            c.Add Poly(Array(0, bf, bf, t, t, bf, bf, 0), Array(0, 0, t, t, d - t, d - t, d, d), _
                       Array(ro, 0, 0, ri, ri, 0, 0, ro))
            b = bf - t / 2: hh = d - t
            gScKind = 1: gScX = t / 2 - 3 * b * b / (6 * b + hh): gScY = d / 2
        Case "LC"
            ' Lipped C (purlin): web at the left, lips turned in
            d = Dv(sp, "D"): bf = Dv(sp, "B"): L = Dv(sp, "L")
            c.Add Poly(Array(0, bf, bf, bf - t, bf - t, t, t, bf - t, bf - t, bf, bf, 0), _
                       Array(0, 0, L, L, t, t, d - t, d - t, d - L, d - L, d, d), _
                       Array(ro, ro, 0, 0, ri, ri, ri, ri, 0, 0, ro, ro))
            b = bf - t: hh = d - t: cc = L - t / 2
            e = b * (3 * hh * hh * b + cc * (6 * hh * hh - 8 * cc * cc)) / _
                (hh ^ 3 + 6 * hh * hh * b + cc * (8 * cc * cc - 12 * hh * cc + 6 * hh * hh))
            gScKind = 1: gScX = t / 2 - e: gScY = d / 2
        Case "LZ"
            ' Z purlin: web at x 0..t, flange E to the right at the bottom,
            ' flange F to the left at the top, lips turned in
            d = Dv(sp, "D"): e = Dv(sp, "E"): f = Dv(sp, "F"): L = Dv(sp, "L")
            c.Add Poly(Array(0, e, e, e - t, e - t, t, t, t - f, t - f, 2 * t - f, 2 * t - f, 0), _
                       Array(0, 0, L, L, t, t, d, d, d - L, d - L, d - t, d - t), _
                       Array(ro, ro, 0, 0, ri, ri, ro, ro, 0, 0, ri, ri))
        Case "L"
            ' Leg a up the left side, leg b along the bottom, heel bottom-left
            a = Dv(sp, "a"): b = Dv(sp, "b"): r1 = Dv(sp, "r1"): r2 = Dv(sp, "r2")
            c.Add Poly(Array(0, b, b, t, t, 0), Array(0, 0, t, t, a, a), Array(0, 0, r2, r1, r2, 0))
            gScKind = 1: gScX = t / 2: gScY = t / 2
        Case "LCF"
            a = Dv(sp, "a"): b = Dv(sp, "b")
            c.Add Poly(Array(0, b, b, t, t, 0), Array(0, 0, t, t, a, a), Array(ro, 0, 0, ri, 0, 0))
            gScKind = 1: gScX = t / 2: gScY = t / 2
        Case "STRUT", "STRUT2"
            ' Opening at the top, lips turned in and down. STRUT2 = two channels
            ' back to back (the second one opens downwards).
            W = Dv(sp, "W"): Ht = Dv(sp, "H"): L = Dv(sp, "lip")
            xs1 = (W - Dv(sp, "slot")) / 2: xs2 = (W + Dv(sp, "slot")) / 2
            ux = Array(W, xs2, xs2, xs2 + t, xs2 + t, W - t, W - t, t, t, xs1 - t, xs1 - t, xs1, xs1, 0)
            uy = Array(Ht, Ht, Ht - L, Ht - L, Ht - t, Ht - t, t, t, Ht - t, Ht - t, Ht - L, Ht - L, Ht, Ht)
            ur = Array(ro, ro, 0, 0, ri, ri, ri, ri, ri, ri, 0, 0, ro, ro)
            n = IIf(sp.shape = "STRUT", 16, 28)
            ReDim px(n - 1): ReDim py(n - 1): ReDim pr(n - 1)
            For i = 0 To 13
                px(i) = ux(i): py(i) = uy(i): pr(i) = ur(i)
            Next i
            If sp.shape = "STRUT" Then
                px(14) = 0: py(14) = 0: pr(14) = ro
                px(15) = W: py(15) = 0: pr(15) = ro
            Else
                For i = 0 To 13
                    px(14 + i) = ux(13 - i): py(14 + i) = -uy(13 - i): pr(14 + i) = ur(13 - i)
                Next i
            End If
            c.Add Array("P", px, py, pr)
            If sp.shape = "STRUT" Then gScKind = -1
        Case "TSLOT"
            TSlotLoops sp, c
    End Select
    Set RawLoops = c
End Function

' Insulated duct: the outer loop is the insulation, the duct's outer wall is
' drawn as construction geometry so you can still see it
Private Function InsWall(c As Collection, ByVal W As Double, ByVal Ht As Double, ByVal ro As Double) As Collection
    Dim out As New Collection, lp As Variant
    lp = RectLoop(W, Ht, ro)
    out.Add c(1): out.Add c(2): out.Add Array("XP", lp(1), lp(2), lp(3))
    Set InsWall = out
End Function

' T-slot framing (simplified): square module cells, a T-slot in the middle of
' every module on each face, a bore at the centre of every cell
Private Sub TSlotLoops(sp As PSpec, c As Collection)
    Dim W As Double, Ht As Double, md As Double, sl As Double, lip As Double, uw As Double, sd As Double
    Dim r As Double, px() As Double, py() As Double, pr() As Double, n As Integer, k As Integer, j As Integer
    Dim cxs As Variant, cys As Variant, dxs As Variant, dys As Variant, nxs As Variant, nys As Variant
    Dim ln As Double, ns As Integer, ctr As Double, ss As Variant, nn As Variant, i As Integer
    W = Dv(sp, "W"): Ht = Dv(sp, "H"): md = Dv(sp, "mod"): sl = Dv(sp, "slot"): lip = Dv(sp, "lip")
    uw = Dv(sp, "uw"): sd = Dv(sp, "sd"): r = Dv(sp, "r")
    cxs = Array(0, W, W, 0): cys = Array(0, 0, Ht, Ht)          ' corners
    dxs = Array(1, 0, -1, 0): dys = Array(0, 1, 0, -1)          ' along the face
    nxs = Array(0, -1, 0, 1): nys = Array(1, 0, -1, 0)          ' into the section
    ss = Array(-sl / 2, -sl / 2, -uw / 2, -uw / 2, uw / 2, uw / 2, sl / 2, sl / 2)
    nn = Array(0, lip, lip, sd, sd, lip, lip, 0)
    ReDim px(200): ReDim py(200): ReDim pr(200)
    For k = 0 To 3
        px(n) = cxs(k): py(n) = cys(k): pr(n) = r: n = n + 1
        ln = IIf(k Mod 2 = 0, W, Ht)
        ns = CInt(ln / md)
        For j = 0 To ns - 1
            ctr = md / 2 + j * md
            For i = 0 To 7
                px(n) = cxs(k) + dxs(k) * (ctr + ss(i)) + nxs(k) * nn(i)
                py(n) = cys(k) + dys(k) * (ctr + ss(i)) + nys(k) * nn(i)
                pr(n) = 0: n = n + 1
            Next i
        Next j
    Next k
    ReDim Preserve px(n - 1): ReDim Preserve py(n - 1): ReDim Preserve pr(n - 1)
    c.Add Array("P", px, py, pr)
    For j = 0 To CInt(W / md) - 1
        For k = 0 To CInt(Ht / md) - 1
            c.Add Array("C", Dv(sp, "bore") / 2, md / 2 + j * md, md / 2 + k * md)
        Next k
    Next j
End Sub

Private Function RectLoop(ByVal w As Double, ByVal ht As Double, ByVal r As Double) As Variant
    RectLoop = Poly(Array(-w / 2, w / 2, w / 2, -w / 2), Array(-ht / 2, -ht / 2, ht / 2, ht / 2), Array(r, r, r, r))
End Function

Private Function Poly(xs As Variant, ys As Variant, rs As Variant) As Variant
    Dim n As Integer, i As Integer, x() As Double, y() As Double, r() As Double
    n = UBound(xs) + 1
    ReDim x(n - 1): ReDim y(n - 1): ReDim r(n - 1)
    For i = 0 To n - 1
        x(i) = xs(i): y(i) = ys(i): r(i) = rs(i)
    Next i
    Poly = Array("P", x, y, r)
End Function

' Half width / height of the bounding box (mm), insulation included
Private Sub BBox(sp As PSpec, hx As Double, hy As Double, Optional ByVal withIns As Boolean = True)
    Dim c As Collection, k As Integer, lp As Variant, i As Integer, xs As Variant, ys As Variant
    hx = 0: hy = 0
    Set c = Loops(sp, withIns)
    For k = 1 To c.Count
        lp = c(k)
        If Right(lp(0), 1) = "C" Then
            If Abs(lp(2)) + lp(1) > hx Then hx = Abs(lp(2)) + lp(1)
            If Abs(lp(3)) + lp(1) > hy Then hy = Abs(lp(3)) + lp(1)
        Else
            xs = lp(1): ys = lp(2)
            For i = 0 To UBound(xs)
                If Abs(xs(i)) > hx Then hx = Abs(xs(i))
                If Abs(ys(i)) > hy Then hy = Abs(ys(i))
            Next i
        End If
    Next k
End Sub

' Corner arcs of a polygon loop. For each corner i: tangent points A (on the
' edge in) and B (on the edge out), arc mid point M and centre O.
' Returns "" or the problem.
Private Function LoopGeom(lp As Variant, ax() As Double, ay() As Double, bx() As Double, bby() As Double, _
                          mx() As Double, my() As Double, ox() As Double, oy() As Double) As String
    Dim xs As Variant, ys As Variant, rs As Variant, n As Integer, i As Integer, p As Integer, q As Integer
    Dim ux As Double, uy As Double, vx As Double, vy As Double, lu As Double, lv As Double, cosT As Double
    Dim dist() As Double, sx As Double, sy As Double, ls As Double, hc As Double, el As Double
    xs = lp(1): ys = lp(2): rs = lp(3)
    n = UBound(xs) + 1
    ReDim ax(n - 1): ReDim ay(n - 1): ReDim bx(n - 1): ReDim bby(n - 1)
    ReDim mx(n - 1): ReDim my(n - 1): ReDim ox(n - 1): ReDim oy(n - 1): ReDim dist(n - 1)
    For i = 0 To n - 1
        p = (i + n - 1) Mod n: q = (i + 1) Mod n
        ux = xs(i) - xs(p): uy = ys(i) - ys(p): lu = Sqr(ux * ux + uy * uy)
        vx = xs(q) - xs(i): vy = ys(q) - ys(i): lv = Sqr(vx * vx + vy * vy)
        If lu < 0.000001 Or lv < 0.000001 Then LoopGeom = "Two corners of the outline coincide - check the dimensions.": Exit Function
        ux = ux / lu: uy = uy / lu: vx = vx / lv: vy = vy / lv
        ax(i) = xs(i): ay(i) = ys(i): bx(i) = xs(i): bby(i) = ys(i)
        mx(i) = xs(i): my(i) = ys(i)
        If rs(i) > 0 Then
            cosT = -(ux * vx + uy * vy)                        ' angle between the two edges
            If cosT > 0.9999 Or cosT < -0.9999 Then LoopGeom = "An outline edge folds back on itself - check the dimensions.": Exit Function
            dist(i) = rs(i) / Sqr((1 - cosT) / (1 + cosT))     ' r / tan(half angle)
            ax(i) = xs(i) - ux * dist(i): ay(i) = ys(i) - uy * dist(i)
            bx(i) = xs(i) + vx * dist(i): bby(i) = ys(i) + vy * dist(i)
            sx = -ux + vx: sy = -uy + vy: ls = Sqr(sx * sx + sy * sy)
            sx = sx / ls: sy = sy / ls                         ' bisector
            hc = rs(i) / Sqr((1 - cosT) / 2)                   ' corner to centre = r / sin(half angle)
            ox(i) = xs(i) + sx * hc: oy(i) = ys(i) + sy * hc
            mx(i) = xs(i) + sx * (hc - rs(i)): my(i) = ys(i) + sy * (hc - rs(i))
        End If
    Next i
    For i = 0 To n - 1
        q = (i + 1) Mod n
        el = Sqr((xs(q) - xs(i)) ^ 2 + (ys(q) - ys(i)) ^ 2)
        If dist(i) + dist(q) > el + 0.00001 Then
            LoopGeom = "A corner radius is too big for the edge it sits on - reduce it."
            Exit Function
        End If
    Next i
End Function

' Outline points of a polygon loop with its corner arcs sampled. m = count.
Private Function LoopPoints(lp As Variant, px() As Double, py() As Double) As Long
    Dim ax() As Double, ay() As Double, bx() As Double, bby() As Double, mx() As Double, my() As Double
    Dim ox() As Double, oy() As Double, n As Integer, i As Integer, j As Integer, rs As Variant
    Dim m As Long, a0 As Double, a1 As Double, da As Double, rr As Double
    If LoopGeom(lp, ax, ay, bx, bby, mx, my, ox, oy) <> "" Then Exit Function
    rs = lp(3): n = UBound(rs) + 1
    ReDim px(n * 25): ReDim py(n * 25): m = 0
    For i = 0 To n - 1
        If rs(i) > 0 Then
            a0 = Atan2(ay(i) - oy(i), ax(i) - ox(i)): a1 = Atan2(bby(i) - oy(i), bx(i) - ox(i))
            da = a1 - a0
            Do While da > PI: da = da - 2 * PI: Loop
            Do While da < -PI: da = da + 2 * PI: Loop
            rr = rs(i)
            For j = 0 To 24
                px(m) = ox(i) + rr * Cos(a0 + da * j / 24): py(m) = oy(i) + rr * Sin(a0 + da * j / 24): m = m + 1
            Next j
        Else
            px(m) = ax(i): py(m) = ay(i): m = m + 1
        End If
    Next i
    LoopPoints = m
End Function

'===============================================================================
' Section properties (mm units): area, centroid (from the origin), second
' moments about the centroid. Insulation is left out (it isn't structural).
'===============================================================================
Private Sub SectionProps(sp As PSpec, A As Double, xc As Double, yc As Double, _
                         Ix As Double, Iy As Double, Ixy As Double)
    Dim c As Collection, k As Integer, lp As Variant, first As Boolean, sg As Double
    Dim la As Double, sx As Double, sy As Double, ixx As Double, iyy As Double, ixy2 As Double
    Dim tA As Double, tSx As Double, tSy As Double, tIxx As Double, tIyy As Double, tIxy As Double
    Dim r As Double, px() As Double, py() As Double, m As Long, i As Long, j As Long, cr As Double
    Set c = Loops(sp, False)
    first = True
    For k = 1 To c.Count
        lp = c(k)
        If Left(lp(0), 1) <> "X" Then
            la = 0: sx = 0: sy = 0: ixx = 0: iyy = 0: ixy2 = 0
            If lp(0) = "C" Then
                r = lp(1): la = PI * r * r
                sx = la * lp(3): sy = la * lp(2)
                ixx = PI * r ^ 4 / 4 + la * lp(3) ^ 2: iyy = PI * r ^ 4 / 4 + la * lp(2) ^ 2
                ixy2 = la * lp(2) * lp(3)
            Else
                m = LoopPoints(lp, px, py)
                For i = 0 To m - 1
                    j = (i + 1) Mod m
                    cr = px(i) * py(j) - px(j) * py(i)
                    la = la + cr / 2
                    sx = sx + (py(i) + py(j)) * cr / 6
                    sy = sy + (px(i) + px(j)) * cr / 6
                    ixx = ixx + (py(i) ^ 2 + py(i) * py(j) + py(j) ^ 2) * cr / 12
                    iyy = iyy + (px(i) ^ 2 + px(i) * px(j) + px(j) ^ 2) * cr / 12
                    ixy2 = ixy2 + (px(i) * py(j) + 2 * px(i) * py(i) + 2 * px(j) * py(j) + px(j) * py(i)) * cr / 24
                Next i
                If la < 0 Then la = -la: sx = -sx: sy = -sy: ixx = -ixx: iyy = -iyy: ixy2 = -ixy2
            End If
            sg = IIf(first, 1, -1): first = False
            tA = tA + sg * la: tSx = tSx + sg * sx: tSy = tSy + sg * sy
            tIxx = tIxx + sg * ixx: tIyy = tIyy + sg * iyy: tIxy = tIxy + sg * ixy2
        End If
    Next k
    A = tA
    If A <= 0 Then Exit Sub
    xc = tSy / A: yc = tSx / A
    Ix = tIxx - A * yc * yc: Iy = tIyy - A * xc * xc: Ixy = tIxy - A * xc * yc
End Sub

' Area of the structural section (mm2)
Private Function ProfileArea(sp As PSpec) As Double
    Dim A As Double, xc As Double, yc As Double, Ix As Double, Iy As Double, Ixy As Double
    SectionProps sp, A, xc, yc, Ix, Iy, Ixy
    ProfileArea = A
End Function

Private Function Atan2(ByVal y As Double, ByVal x As Double) As Double
    If x > 0 Then
        Atan2 = Atn(y / x)
    ElseIf x < 0 Then
        Atan2 = Atn(y / x) + IIf(y >= 0, PI, -PI)
    Else
        Atan2 = IIf(y >= 0, PI / 2, -PI / 2)
    End If
End Function

'===============================================================================
' Checks before modelling. Returns the first problem, or "".
'===============================================================================
Private Function ValidateSpec(sp As PSpec) As String
    Dim m As String, i As Integer, c As Collection, k As Integer, lp As Variant, msg As String
    Dim ax() As Double, ay() As Double, bx() As Double, bby() As Double, mx() As Double, my() As Double
    Dim ox() As Double, oy() As Double, t As Double, s As Double, md As Double, ri As Double
    For i = 0 To sp.nv - 1
        Select Case sp.keys(i)
            Case "r", "ro", "ri", "r1", "r2", "slope", "ins"
                Chk m, sp.v(i) < 0, KeyLabel(sp.shape, CStr(sp.keys(i))) & " can't be negative."
            Case Else
                Chk m, sp.v(i) <= 0, KeyLabel(sp.shape, CStr(sp.keys(i))) & " must be more than 0."
        End Select
    Next i
    If m <> "" Then ValidateSpec = m: Exit Function
    t = Dv(sp, "t"): ri = Dv(sp, "ri")
    Select Case sp.shape
        Case "CHS", "DUCTC": Chk m, t >= Dv(sp, "OD") / 2, "Wall is too thick for the diameter."
        Case "RHS"
            Chk m, 2 * t >= Dv(sp, "B") Or 2 * t >= Dv(sp, "H"), "Wall is too thick for the section."
        Case "DUCTR"
            Chk m, 2 * t >= Dv(sp, "W") Or 2 * t >= Dv(sp, "H"), "Wall is too thick for the duct."
        Case "DUCTO"
            Chk m, Dv(sp, "W") < Dv(sp, "H"), "A flat oval duct's width must be at least its height."
            Chk m, 2 * t >= Dv(sp, "H"), "Wall is too thick for the duct."
        Case "I", "C", "IT"
            Chk m, 2 * Dv(sp, "tf") >= Dv(sp, "d"), "Flanges are too thick for the depth."
            Chk m, Dv(sp, "tw") >= Dv(sp, "bf") * IIf(sp.shape = "C", 0.9, 1), "Web is too thick for the flange width."
            s = Dv(sp, "slope") / 100
            If s > 0 Then Chk m, Dv(sp, "tf") - s * IIf(sp.shape = "C", Dv(sp, "bf") / 2, (Dv(sp, "bf") - Dv(sp, "tw")) / 4) <= 0.1, _
                "Flange slope leaves no thickness at the toe."
        Case "T"
            Chk m, Dv(sp, "tf") >= Dv(sp, "d"), "Flange is too thick for the depth."
            Chk m, Dv(sp, "tw") >= Dv(sp, "bf"), "Stem is too thick for the flange width."
        Case "L", "LCF"
            Chk m, t >= Dv(sp, "a") Or t >= Dv(sp, "b"), "Thickness must be less than both legs."
        Case "CCF"
            Chk m, 2 * t >= Dv(sp, "d") Or t >= Dv(sp, "bf"), "Thickness is too big for the section."
        Case "LC", "LZ"
            Chk m, 2 * t >= Dv(sp, "D"), "Thickness is too big for the depth."
            Chk m, 2 * Dv(sp, "L") >= Dv(sp, "D"), "Lips are too long for the depth."
            Chk m, Dv(sp, "L") <= t, "Lips must be longer than the thickness."
            If sp.shape = "LZ" Then Chk m, 2 * t >= Dv(sp, "F") Or Dv(sp, "F") > Dv(sp, "E"), _
                "Flange F must be more than 2 x thickness and not more than flange E."
        Case "STRUT", "STRUT2"
            Chk m, (Dv(sp, "W") - Dv(sp, "slot")) / 2 <= 2 * t + 2 * ri, "Slot is too wide for the channel."
            Chk m, Dv(sp, "lip") >= Dv(sp, "H") - t - ri, "Lips are too long for the depth."
            Chk m, Dv(sp, "lip") <= t + ri, "Lips must be longer than thickness + inside radius."
        Case "TSLOT"
            md = Dv(sp, "mod")
            Chk m, Abs(Dv(sp, "W") / md - CInt(Dv(sp, "W") / md)) > 0.001 Or _
                   Abs(Dv(sp, "H") / md - CInt(Dv(sp, "H") / md)) > 0.001, "Width and height must be whole multiples of the module."
            Chk m, Dv(sp, "slot") >= Dv(sp, "uw"), "Slot opening must be narrower than the undercut."
            Chk m, Dv(sp, "lip") >= Dv(sp, "sd"), "Slot lip must be thinner than the slot depth."
            Chk m, md / 2 - Dv(sp, "uw") / 2 <= Dv(sp, "sd"), "Undercut is too wide (slots on adjacent faces would meet)."
            Chk m, 2 * Dv(sp, "sd") + Dv(sp, "bore") >= md, "Slots are too deep for the centre bore."
    End Select
    If m <> "" Then ValidateSpec = m: Exit Function
    Set c = Loops(sp)
    For k = 1 To c.Count
        lp = c(k)
        If Right(lp(0), 1) = "P" Then
            msg = LoopGeom(lp, ax, ay, bx, bby, mx, my, ox, oy)
            Chk m, msg <> "", msg
        End If
    Next k
    ValidateSpec = m
End Function

Private Sub Chk(msg As String, ByVal bad As Boolean, ByVal text As String)
    If msg = "" And bad Then msg = text
End Sub

'===============================================================================
' Public interface used by ProfileForm
'===============================================================================
Public Function PG_Regions() As Variant
    Dim i As Integer, out As String
    LoadCatalog
    For i = 0 To gNT - 1
        If InStr(out & "|", "|" & gHdr(i)(1) & "|") = 0 Then out = out & "|" & gHdr(i)(1)
    Next i
    PG_Regions = Split(Mid(out, 2), "|")
End Function

' Type indexes in a region
Public Function PG_Types(ByVal region As String) As Variant
    Dim i As Integer, out As String
    LoadCatalog
    For i = 0 To gNT - 1
        If gHdr(i)(1) = region Then out = out & " " & i
    Next i
    PG_Types = Split(Mid(out, 2), " ")
End Function

Public Function PG_TypeLabel(ByVal ti As Integer) As String
    LoadCatalog
    PG_TypeLabel = Hdr(ti, "label") & "  (" & Hdr(ti, "std") & ")"
End Function

Public Function PG_TypeKey(ByVal ti As Integer) As String
    LoadCatalog
    If ti >= 0 And ti < gNT Then PG_TypeKey = Hdr(ti, "key")
End Function

' Type index for a key ("" or unknown = -1)
Public Function PG_TypeByKey(ByVal key As String) As Integer
    LoadCatalog
    PG_TypeByKey = TypeIndex(key)
End Function

Public Function PG_Sizes(ByVal ti As Integer) As Variant
    Dim i As Integer, out() As String, n As Integer
    LoadCatalog
    n = UBound(gSizes(ti))
    If n < 0 Then PG_Sizes = Array(): Exit Function
    ReDim out(n)
    For i = 0 To n
        out(i) = Split(gSizes(ti)(i), "~")(0)
    Next i
    PG_Sizes = out
End Function

Public Function PG_Unit(ByVal ti As Integer) As String
    LoadCatalog
    PG_Unit = Hdr(ti, "unit")
End Function

Public Function PG_Grade(ByVal ti As Integer) As String
    LoadCatalog
    PG_Grade = Hdr(ti, "grade")
End Function

' Grades offered for a type (the catalogue grade is always in the list)
Public Function PG_Grades(ByVal ti As Integer) As Variant
    LoadCatalog
    PG_Grades = Split(GradeList(ti), "|")
End Function

Private Function GradeList(ByVal ti As Integer) As String
    Dim k As String
    k = Hdr(ti, "key")
    Select Case k
        Case "AU_CHS", "AU_SHS", "AU_RHS": GradeList = "C250L0|C350L0|C450L0"
        Case "AU_PIPEM", "AU_PIPEH": GradeList = "AS 1074|C250L0|C350L0"
        Case "AU_UB", "AU_UC", "AU_PFC", "AU_EA", "AU_UA", "AU_FLAT":
            GradeList = "300|300PLUS|350|300L0|350L0"
        Case "AU_RBAR", "AU_SBAR": GradeList = "300|350|1020|1045|4140|304 stainless|316 stainless"
        Case "AU_MGP": GradeList = "MGP10|MGP12|MGP15"
        Case "AU_F17": GradeList = "F14|F17|F27"
        Case "EU_CHS", "EU_SHS", "EU_RHS": GradeList = "S235JRH|S275J0H|S275J2H|S355J0H|S355J2H|S420MH|S460MH"
        Case "EU_PIPEM", "EU_PIPEH": GradeList = "S195T"
        Case "EU_RBAR", "EU_SBAR": GradeList = "S235JR|S275JR|S355J2|C45|42CrMo4|1.4301 stainless|1.4404 stainless"
        Case "EU_C24", "EU_CLS": GradeList = "C16|C24|C30|GL24h|GL28h"
        Case "US_HSSSQ", "US_HSSRECT", "US_HSSRND": GradeList = "A500 Gr B|A500 Gr C|A1085"
        Case "US_PIPE40", "US_PIPE80": GradeList = "A53 Gr B|A106 Gr B|304 stainless|316 stainless"
        Case "US_W": GradeList = "A992|A572 Gr 50|A36"
        Case "US_RBAR", "US_SBAR": GradeList = "A36|1018|1045|4140|304 stainless|316 stainless"
        Case "US_LUMBER": GradeList = "SPF No.2|DF-L No.2|SYP No.2|Select Structural"
        Case "AU_TFB", "AU_BT", "AU_CT": GradeList = "300|300PLUS|350"
        Case "AU_CEE", "AU_ZED": GradeList = "G450 Z350|G450 Z450|G500 Z350"
        Case "AU_CFA", "AU_CFC": GradeList = "C450L0|C350L0"
        Case "EU_CFA", "EU_CFC": GradeList = "S235JR|S355MC|S420MC"
        Case "AU_STRUT", "AU_STRUT2", "EU_STRUT", "EU_STRUT2"
            GradeList = "Pre-galvanised|Hot-dip galvanised|304 stainless|316 stainless"
        Case "US_STRUT", "US_STRUT2"
            GradeList = "Pre-galvanized|Hot-dip galvanized|304 stainless|316 stainless"
        Case "US_WT": GradeList = "A992|A572 Gr 50|A36"
        Case "AU_LVL": GradeList = "LVL11|LVL13|LVL14|LVL15"
        Case "AU_GLULAM": GradeList = "GL8|GL10|GL13|GL17|GL18"
        Case "EU_GLULAM": GradeList = "GL24h|GL28h|GL30c|GL32h"
        Case "EU_LVL": GradeList = "LVL 48 P|LVL 50 P"
        Case "US_LVL": GradeList = "1.9E|2.0E|2.2E"
        Case "US_GLULAM": GradeList = "24F-V4|24F-V8|20F-V7"
        Case "AU_IJOIST", "EU_IJOIST", "US_IJOIST": GradeList = "Typical"
        Case "AL_TSLOT": GradeList = "6063-T5|6063-T6"
        Case Else
            If Left(k, 3) = "AL_" Or Left(Hdr(ti, "region"), 9) = "Aluminium" Then
                GradeList = "6060-T5|6061-T6|6063-T5|6063-T6|6005A-T6"
            ElseIf InStr(k, "DUCT") > 0 Then
                GradeList = "Galvanised steel|Stainless 304|Aluminium"
            ElseIf Left(k, 3) = "EU_" Then
                GradeList = "S235JR|S275JR|S355J0|S355J2"           ' EN sections, angles, flats
            Else
                GradeList = "A36|A572 Gr 50"                          ' US channels, angles, flats
            End If
    End Select
    If InStr("|" & GradeList & "|", "|" & Hdr(ti, "grade") & "|") = 0 Then _
        GradeList = Hdr(ti, "grade") & "|" & GradeList
End Function

Public Function PG_DimKeys(ByVal ti As Integer) As Variant
    LoadCatalog
    PG_DimKeys = ShapeKeys(Hdr(ti, "shape"))
End Function

Public Function PG_DimLabel(ByVal ti As Integer, ByVal key As String) As String
    LoadCatalog
    PG_DimLabel = KeyLabel(Hdr(ti, "shape"), key) & IIf(key = "slope", "", " (" & Hdr(ti, "unit") & ")")
End Function

' Catalogue value in the type's own unit (as shown in the window)
Public Function PG_DimValue(ByVal ti As Integer, ByVal si As Integer, ByVal key As String) As Double
    Dim parts As Variant, keys As Variant, i As Integer, vals As Variant
    LoadCatalog
    If si < 0 Or si > UBound(gSizes(ti)) Then Exit Function
    parts = Split(gSizes(ti)(si), "~")
    keys = ShapeKeys(Hdr(ti, "shape"))
    vals = Split(parts(2), ",")
    For i = 0 To UBound(keys)
        If keys(i) = key And i <= UBound(vals) Then PG_DimValue = Val(vals(i))
    Next i
End Function

Public Function PG_FileName(ByVal ti As Integer, ByVal si As Integer) As String
    LoadCatalog
    If si >= 0 And si <= UBound(gSizes(ti)) Then PG_FileName = Split(gSizes(ti)(si), "~")(1)
End Function

Public Function PG_Preview(ch As Variant) As String
    Dim sp As PSpec, msg As String, n As Long
    If Not ApplyChoice(ch, sp) Then
        PG_Preview = "Choose a size"
    ElseIf Not TemplateInChoiceOK(ch) Then
        PG_Preview = "Check: part template not found (or not a .prtdot file)"
    ElseIf ch(2) = 2 Then
        n = BatchCount(sp.ti, CInt(ch(3)))
        If gConfig Then
            PG_Preview = "Batch: " & UBound(BatchTypes(sp.ti, CInt(ch(3)))) + 1 & " configured files (" & n & _
                         " sizes) into " & BatchWhere(sp.ti, CInt(ch(3))) & _
                         IIf(gOverwrite, " - existing files replaced", " - existing files skipped")
        Else
            PG_Preview = "Batch: " & n & " profiles into " & BatchWhere(sp.ti, CInt(ch(3))) & _
                         IIf(gOverwrite, " - existing files replaced", " - existing files skipped") & _
                         IIf(n > 150, "  (this takes a while)", "")
        End If
        If gTest Then PG_Preview = PG_Preview & vbCrLf & "Each saved file is tested as a structural member."
    Else
        msg = ValidateSpec(sp)
        If msg <> "" Then
            PG_Preview = "Check: " & msg
        Else
            PG_Preview = IIf(sp.custom, "Custom (based on " & Hdr(sp.ti, "std") & ")", Hdr(sp.ti, "std")) & _
                "   " & Description(sp) & "   " & Fmt(ProfileArea(sp)) & " mm2" & _
                IIf(HasMass(sp), ", " & Fmt(Mass(sp)) & " kg/m", "") & vbCrLf & _
                "File: " & RegionFolder(Hdr(sp.ti, "region")) & "\" & Hdr(sp.ti, "folder") & "\" & _
                FileStem(sp, CStr(ch(8))) & ".SLDLFP"
        End If
    End If
End Function

Public Function PG_Check(ch As Variant) As String
    Dim sp As PSpec, msg As String
    If Not ApplyChoice(ch, sp) Then
        msg = "Choose a size."
    ElseIf Not TemplateInChoiceOK(ch) Then
        msg = "The part template wasn't found, or isn't a .prtdot file:" & vbCrLf & ch(7)
    ElseIf ch(2) = 2 Then
        If Not FolderOK(CStr(ch(4))) Then msg = "Choose an existing profiles folder for the batch."
    Else
        msg = ValidateSpec(sp)
        If msg = "" And ch(5) And Not FolderOK(CStr(ch(4))) Then _
            msg = "The profiles folder doesn't exist (or untick 'Offer to save')."
        If msg = "" And SafeName(CStr(ch(8))) <> Trim(CStr(ch(8))) Then _
            msg = "The file name can't contain \ / : * ? "" < > |"
    End If
    PG_Check = msg
End Function

Public Sub PG_Submit(ch As Variant)
    gChoice = ch
    gSubmitted = True
End Sub

Private Function TemplateInChoiceOK(ch As Variant) As Boolean
    Dim tpl As String
    tpl = Trim(Replace(CStr(ch(7)), Chr(34), ""))
    TemplateInChoiceOK = (tpl = "") Or TemplateOK(tpl)
End Function

Public Function PG_Template() As String
    PG_Template = GetSetting(REG_APP, "Paths", "Template", "")
    If PG_Template = "" Then PG_Template = GetSetting("FastenerGenerator", "Paths", "Template", "")
    If PG_Template = "" Then PG_Template = swApp.GetUserPreferenceStringValue(8)
End Function

Public Sub PG_SaveTemplate(ByVal tpl As String)
    tpl = Trim(Replace(tpl, Chr(34), ""))
    If TemplateOK(tpl) Then SaveSetting REG_APP, "Paths", "Template", tpl
End Sub

'===============================================================================
' Naming and properties
'===============================================================================
Private Function Description(sp As PSpec) As String
    Dim pre As String
    pre = Hdr(sp.ti, "prefix")
    Description = IIf(pre = "", "", pre & " ") & sp.label
    If sp.custom Then Description = Description & " (CUSTOM)"
    If Dv(sp, "ins") > 0 Then Description = Description & " + " & Fmt(Dv(sp, "ins") / UnitFactor(sp.ti)) & " " & _
                                             Hdr(sp.ti, "unit") & " insulation"
End Function

' File name: the typed name, else the catalogue name (+ _CUSTOM if edited)
Private Function FileStem(sp As PSpec, ByVal typed As String) As String
    typed = Trim(typed)
    If typed <> "" And typed <> sp.fileName Then
        FileStem = SafeName(typed)
    Else
        FileStem = sp.fileName & IIf(sp.custom, "_CUSTOM", "")
        If Dv(sp, "ins") > 0 Then FileStem = FileStem & "_INS" & Replace(Fmt(Dv(sp, "ins") / UnitFactor(sp.ti)), ".", "p")
    End If
End Function

Private Function SafeName(ByVal s As String) As String
    Dim c As Variant
    s = Trim(s)
    For Each c In Array("\", "/", ":", "*", "?", Chr(34), "<", ">", "|")
        s = Replace(s, c, "-")
    Next c
    SafeName = s
End Function

' Timber and T-slot framing get no mass (density varies / outline simplified)
Private Function IsTimber(sp As PSpec) As Boolean
    IsTimber = (sp.shape = "TIMBER") Or (InStr(Hdr(sp.ti, "key"), "IJOIST") > 0)
End Function

Private Function HasMass(sp As PSpec) As Boolean
    HasMass = Not IsTimber(sp) And sp.shape <> "TSLOT"
End Function

' kg per metre: steel, or stainless / aluminium when the grade or region says so
Private Function Mass(sp As PSpec) As Double
    Dim rho As Double, g As String
    If Not HasMass(sp) Then Exit Function
    g = LCase(sp.grade)
    rho = STEEL_DENSITY
    If InStr(g, "stainless") > 0 Or Left(g, 2) = "1." Then rho = 7950
    If InStr(g, "alumin") > 0 Or Left(Hdr(sp.ti, "region"), 9) = "Aluminium" Or g Like "[5-7]0##*-t#*" Then rho = 2700
    Mass = ProfileArea(sp) * 0.000001 * rho
End Function

' Short number: no trailing zeros ("25", "2.5")
Private Function Fs(ByVal x As Double) As String
    Fs = Fmt(x)
    If Right(Fs, 2) = ".0" Then Fs = Left(Fs, Len(Fs) - 2)
End Function

' Four significant figures, "." decimal point
Private Function Sig(ByVal x As Double) As String
    Dim d As Integer
    If x = 0 Then Sig = "0": Exit Function
    d = Int(Log(Abs(x)) / Log(10#))
    If d >= 3 Then
        Sig = Format(Round(x, 0), "0")
    Else
        Sig = Format(x, "0." & String(3 - d, "0"))
    End If
    Sig = Replace(Sig, ",", ".")
    If InStr(Sig, ".") > 0 Then
        Do While Right(Sig, 1) = "0": Sig = Left(Sig, Len(Sig) - 1): Loop
        If Right(Sig, 1) = "." Then Sig = Left(Sig, Len(Sig) - 1)
    End If
End Function

' Section properties as names and display values, in the type's unit system.
' Centroid and shear centre are measured from the bounding-box centre (the
' sketch origin).
Private Function SecList(sp As PSpec) As Collection
    Dim c As New Collection, A As Double, xc As Double, yc As Double, Ix As Double, Iy As Double, Ixy As Double
    Dim hx As Double, hy As Double, inch As Boolean, Iu As Double, Iv As Double, ang As Double, rr As Double
    Dim scx As Double, scy As Double, scKind As Integer
    inch = (Hdr(sp.ti, "unit") = "in")
    SectionProps sp, A, xc, yc, Ix, Iy, Ixy
    scKind = gScKind: scx = gScX: scy = gScY
    BBox sp, hx, hy, False
    If A <= 0 Then Set SecList = c: Exit Function
    c.Add Array("Area", PU(A, 2, inch))
    If HasMass(sp) Then
        c.Add Array("MassPerMetre", Fmt(Mass(sp)) & " kg/m")
        If inch Then c.Add Array("WeightPerFoot", Fmt(Mass(sp) * 0.671969) & " lb/ft")
    End If
    If sp.shape = "TSLOT" Then
        c.Add Array("SectionNote", "Simplified outline - use the supplier's section properties")
        Set SecList = c: Exit Function
    End If
    c.Add Array("Ix", PU(Ix, 4, inch)): c.Add Array("Iy", PU(Iy, 4, inch))
    c.Add Array("Zx", PU(Ix / (hy + Abs(yc)), 3, inch)): c.Add Array("Zy", PU(Iy / (hx + Abs(xc)), 3, inch))
    c.Add Array("rx", PU(Sqr(Ix / A), 1, inch)): c.Add Array("ry", PU(Sqr(Iy / A), 1, inch))
    If Abs(Ixy) > 0.0001 * (Ix + Iy) Then
        rr = Sqr(((Ix - Iy) / 2) ^ 2 + Ixy ^ 2)
        Iu = (Ix + Iy) / 2 + rr: Iv = (Ix + Iy) / 2 - rr
        ang = 0.5 * Atan2(-2 * Ixy, Ix - Iy) * 180 / PI
        c.Add Array("Iu", PU(Iu, 4, inch)): c.Add Array("Iv", PU(Iv, 4, inch))
        c.Add Array("rv", PU(Sqr(Iv / A), 1, inch))
        c.Add Array("PrincipalAngle", Fmt(ang) & " deg")
    End If
    c.Add Array("Centroid", PU(xc, 1, inch) & ", " & PU(yc, 1, inch) & " from the bounding-box centre")
    If scKind = 1 Then
        c.Add Array("ShearCentre", PU(scx, 1, inch) & ", " & PU(scy, 1, inch) & " from the bounding-box centre")
    ElseIf scKind = 0 Then
        c.Add Array("ShearCentre", "at the centroid")
    End If
    Set SecList = c
End Function

' A value in mm^p shown in the type's units: mm (I in 10^6 mm4, Z in 10^3 mm3) or inches
Private Function PU(ByVal x As Double, ByVal p As Integer, ByVal inch As Boolean) As String
    If inch Then
        PU = Sig(x / IN_MM ^ p) & " in" & IIf(p > 1, CStr(p), "")
    ElseIf p = 4 Then
        PU = Sig(x / 1000000#) & " x10^6 mm4"
    ElseIf p = 3 Then
        PU = Sig(x / 1000#) & " x10^3 mm3"
    Else
        PU = Sig(x) & " mm" & IIf(p > 1, CStr(p), "")
    End If
End Function

Private Sub ApplyProperties(model As Object, sp As PSpec, Optional ByVal cfg As String = "")
    Dim cpm As Object, i As Integer, f As Double, u As String, c As Collection, k As Integer, it As Variant
    Set cpm = model.Extension.CustomPropertyManager(cfg)
    f = UnitFactor(sp.ti): u = Hdr(sp.ti, "unit")
    cpm.Add3 "Description", 30, Description(sp), 2
    cpm.Add3 "Standard", 30, IIf(sp.custom, "Custom (based on " & Hdr(sp.ti, "std") & ")", Hdr(sp.ti, "std")), 2
    cpm.Add3 "Grade", 30, sp.grade, 2
    cpm.Add3 "Profile", 30, Hdr(sp.ti, "label"), 2
    cpm.Add3 "Size", 30, sp.label, 2
    For i = 0 To sp.nv - 1
        If sp.keys(i) = "slope" Then
            cpm.Add3 "Dim_slope", 30, Fmt(sp.v(i)) & " %", 2
        ElseIf Not (sp.keys(i) = "ins" And sp.v(i) = 0) Then
            cpm.Add3 "Dim_" & sp.keys(i), 30, Fmt(sp.v(i) / f) & " " & u, 2
        End If
    Next i
    Set c = SecList(sp)
    For k = 1 To c.Count
        it = c(k)
        cpm.Add3 CStr(it(0)), 30, CStr(it(1)), 2
    Next k
End Sub

'===============================================================================
' Geometry: the profile sketch
'===============================================================================
Private Function BuildProfile(sp As PSpec) As Object
    Dim model As Object
    Set model = NewPart()
    DrawProfile model, sp, "Profile"
    gStep = "custom properties"
    ApplyProperties model, sp
    model.ClearSelection2 True
    model.ViewZoomtofit2
    Set BuildProfile = model
End Function

Private Function NewPart() As Object
    Dim tpl As String
    gStep = "new part from template"
    tpl = GetPartTemplate()
    If tpl = "" Then Err.Raise vbObjectError + 710, , "No part template chosen"
    Set NewPart = swApp.NewDocument(tpl, 0, 0, 0)
    If NewPart Is Nothing Then
        gTemplate = ""
        Err.Raise vbObjectError + 711, , "SolidWorks could not create a part from template:" & vbCrLf & tpl
    End If
End Function

' Draws the profile as one sketch on the Front Plane and names it. Returns the sketch feature.
Private Function DrawProfile(model As Object, sp As PSpec, ByVal sketchName As String) As Object
    Dim sm As Object, c As Collection, k As Integer, lp As Variant, sg As Object
    Dim hx As Double, hy As Double, sk As Object, i As Integer, px As Variant, py As Variant
    Dim A As Double, xc As Double, yc As Double, Ix As Double, Iy As Double, Ixy As Double
    Dim scKind As Integer, scx As Double, scy As Double
    gStep = "profile sketch"
    SectionProps sp, A, xc, yc, Ix, Iy, Ixy
    Set c = Loops(sp)                                     ' also sets the shear centre
    scKind = gScKind: scx = gScX: scy = gScY
    StartSketch model, GetBasePlane(model, 1)             ' Front Plane
    Set sm = model.SketchManager
    For k = 1 To c.Count
        lp = c(k)
        If Right(lp(0), 1) = "C" Then
            Set sg = sm.CreateCircleByRadius(lp(2) * MM, lp(3) * MM, 0, lp(1) * MM)
            If sg Is Nothing Then Err.Raise vbObjectError + 712, , "Could not draw a circle of the profile"
            If Left(lp(0), 1) = "X" Then sg.ConstructionGeometry = True
        Else
            DrawPolyLoop model, lp, (Left(lp(0), 1) = "X")
        End If
    Next k
    ' Pierce points: corners and mid-sides of the bounding box (the origin is
    ' the centre), the centroid and the shear centre
    BBox sp, hx, hy
    px = Array(-hx, 0, hx, -hx, hx, -hx, 0, hx): py = Array(-hy, -hy, -hy, 0, 0, hy, hy, hy)
    For i = 0 To 7
        sm.CreatePoint px(i) * MM, py(i) * MM, 0
    Next i
    If sp.shape <> "TSLOT" Then
        If Abs(xc) > 0.01 Or Abs(yc) > 0.01 Then sm.CreatePoint xc * MM, yc * MM, 0
        If scKind = 1 Then
            If (Abs(scx - xc) > 0.01 Or Abs(scy - yc) > 0.01) And (Abs(scx) > 0.01 Or Abs(scy) > 0.01) Then _
                sm.CreatePoint scx * MM, scy * MM, 0
        End If
    End If
    model.SketchManager.AddToDB = False
    model.SketchManager.InsertSketch True
    Set sk = model.FeatureByPositionReverse(0)
    On Error Resume Next
    sk.Name = sketchName
    On Error GoTo 0
    Set DrawProfile = sk
End Function

' Lines between the corner arcs, arcs at the rounded corners
Private Sub DrawPolyLoop(model As Object, lp As Variant, Optional ByVal constr As Boolean = False)
    Dim ax() As Double, ay() As Double, bx() As Double, bby() As Double, mx() As Double, my() As Double
    Dim ox() As Double, oy() As Double, rs As Variant, n As Integer, i As Integer, q As Integer, msg As String
    Dim sm As Object, segs() As Object, ns As Integer, sg As Object
    msg = LoopGeom(lp, ax, ay, bx, bby, mx, my, ox, oy)
    If msg <> "" Then Err.Raise vbObjectError + 713, , msg
    rs = lp(3): n = UBound(rs) + 1
    Set sm = model.SketchManager
    ReDim segs(2 * n - 1): ns = 0
    For i = 0 To n - 1
        q = (i + 1) Mod n
        If rs(i) > 0 Then
            Set sg = sm.Create3PointArc(ax(i) * MM, ay(i) * MM, 0, bx(i) * MM, bby(i) * MM, 0, mx(i) * MM, my(i) * MM, 0)
            If sg Is Nothing Then Err.Raise vbObjectError + 714, , "Could not draw a corner arc"
            Set segs(ns) = sg: ns = ns + 1
        End If
        If Sqr((ax(q) - bx(i)) ^ 2 + (ay(q) - bby(i)) ^ 2) > 0.000001 Then
            Set sg = sm.CreateLine(bx(i) * MM, bby(i) * MM, 0, ax(q) * MM, ay(q) * MM, 0)
            If sg Is Nothing Then Err.Raise vbObjectError + 715, , "Could not draw a profile edge"
            Set segs(ns) = sg: ns = ns + 1
        End If
    Next i
    ReDim Preserve segs(ns - 1)
    If constr Then
        For i = 0 To ns - 1
            segs(i).ConstructionGeometry = True
        Next i
    End If
    MergeCoincident model, segs
End Sub

'===============================================================================
' Single profile: build, then save only if you say so
'===============================================================================
Private Sub BuildSingle(sp As PSpec, ByVal root As String, ByVal typed As String)
    Dim model As Object, folder As String, path As String, msg As String, errText As String
    msg = ValidateSpec(sp)
    If msg <> "" Then MsgBox msg & vbCrLf & "Nothing was built.", vbExclamation, APP_TITLE: Exit Sub
    On Error GoTo fail
    Set model = BuildProfile(sp)

    gStep = "save"
    root = Trim(Replace(root, Chr(34), ""))
    If root = "" Then Exit Sub
    If Not FolderOK(root) Then
        MsgBox "Folder not found: " & root & vbCrLf & "Profile left open unsaved.", vbExclamation, APP_TITLE
        Exit Sub
    End If
    folder = TypeFolder(root, sp.ti)
    path = folder & FileStem(sp, typed) & ".SLDLFP"
    If FileExists(path) Then
        If FileReadOnly(path) Then
            MsgBox path & vbCrLf & "is read-only (checked in to a PDM vault?). Profile left open unsaved.", _
                   vbExclamation, APP_TITLE
            Exit Sub
        End If
        If IsOpenDoc(path) Then
            MsgBox FileStem(sp, typed) & ".SLDLFP is already open in SOLIDWORKS - close it to replace it." & _
                   vbCrLf & "The new profile is left open unsaved.", vbExclamation, APP_TITLE
            Exit Sub
        End If
        If MsgBox(path & vbCrLf & "already exists. Overwrite it?" & vbCrLf & vbCrLf & _
                  "(No = leave the new profile open, unsaved)", vbYesNo + vbQuestion + vbDefaultButton2, _
                  APP_TITLE) = vbNo Then Exit Sub
    Else
        If MsgBox("Save the profile as" & vbCrLf & path & " ?" & vbCrLf & vbCrLf & _
                  "(No = leave it open, unsaved)", vbYesNo + vbQuestion, APP_TITLE) = vbNo Then Exit Sub
    End If
    If Not MakeFolders(folder) Then
        MsgBox "Couldn't create the folder:" & vbCrLf & folder & vbCrLf & "Profile left open unsaved.", vbExclamation, APP_TITLE
        Exit Sub
    End If
    msg = SaveProfile(model, path)
    If msg <> "" Then MsgBox msg, vbExclamation, APP_TITLE: Exit Sub
    If gTest Then
        msg = TestProfile(path, "")
        If msg = "" Then
            MsgBox "Saved and tested: it works as a structural member." & vbCrLf & path, vbInformation, APP_TITLE
        Else
            MsgBox "Saved, but the structural member test failed:" & vbCrLf & msg & vbCrLf & path, vbExclamation, APP_TITLE
        End If
    End If
    Exit Sub
fail:
    errText = "Error " & Err.Number & ": " & Err.Description
    MsgBox "Failed at step: " & gStep & vbCrLf & vbCrLf & errText & vbCrLf & vbCrLf & _
        "The part is left open so you can see where it stopped.", vbCritical, APP_TITLE
End Sub

' <root>\<standard folder>\<type folder>\
Private Function TypeFolder(ByVal root As String, ByVal ti As Integer) As String
    If Right(root, 1) <> "\" Then root = root & "\"
    TypeFolder = root & RegionFolder(Hdr(ti, "region")) & "\" & SafeName(Hdr(ti, "folder")) & "\"
End Function

' Configured file: <root>\<standard folder>\<type>.SLDLFP (sizes = configurations)
Private Function ConfigPath(ByVal root As String, ByVal ti As Integer) As String
    If Right(root, 1) <> "\" Then root = root & "\"
    ConfigPath = root & RegionFolder(Hdr(ti, "region")) & "\" & SafeName(Hdr(ti, "folder")) & ".SLDLFP"
End Function

' Saves as a library feature part: the profile sketch(es) are selected so they
' become the library feature, as when saving by hand. "" = OK.
Private Function SaveProfile(model As Object, ByVal path As String, Optional feats As Variant) As String
    Dim sk As Object, errs As Long, warns As Long, i As Integer
    gStep = "save as library feature part"
    model.ClearSelection2 True
    If IsMissing(feats) Then
        Set sk = model.FeatureByName("Profile")
        If sk Is Nothing Then Set sk = model.FeatureByPositionReverse(0)
        If Not sk Is Nothing Then sk.Select2 False, 0
    Else
        For i = LBound(feats) To UBound(feats)
            feats(i).Select2 (i > LBound(feats)), 0
        Next i
    End If
    If Not model.Extension.SaveAs(path, 0, 1, Nothing, errs, warns) Then
        SaveProfile = "Save failed (error code " & errs & ")." & vbCrLf & path & vbCrLf & _
                      "If the folder is in a PDM vault, check the file isn't checked out to someone else."
    ElseIf Not FileExists(path) Then
        SaveProfile = "SOLIDWORKS reported the save but the file isn't there:" & vbCrLf & path
    End If
    model.ClearSelection2 True
End Function

'===============================================================================
' Test: insert a saved profile as a structural member on a 100 mm line in a
' scratch part, check a solid body comes out, close the part unsaved.
' Returns "" if it worked, else what went wrong.
'===============================================================================
Private Function TestProfile(ByVal path As String, ByVal cfg As String) As String
    Dim model As Object, sm As Object, skF As Object, vSegs As Variant, segArr(0) As Object
    Dim grp As Object, grps(0) As Object, f As Object, bodies As Variant, keepStep As String
    keepStep = gStep
    On Error GoTo fail
    gStep = "test: scratch part"
    Set model = NewPart()
    StartSketch model, GetBasePlane(model, 2)             ' Top Plane
    Set sm = model.SketchManager
    sm.CreateLine 0, 0, 0, 0.1, 0, 0
    sm.AddToDB = False
    sm.InsertSketch True
    Set skF = model.FeatureByPositionReverse(0)
    vSegs = skF.GetSpecificFeature2.GetSketchSegments
    If Not IsArray(vSegs) Then TestProfile = "no path line": GoTo done
    Set segArr(0) = vSegs(0)
    gStep = "test: structural member"
    model.ClearSelection2 True
    model.FeatureManager.InsertWeldmentFeature
    Set grp = model.FeatureManager.CreateStructuralMemberGroup
    grp.Segments = segArr
    Set grps(0) = grp
    On Error Resume Next
    Set f = model.FeatureManager.InsertStructuralWeldment5(path, 1, False, grps, cfg)
    If f Is Nothing And cfg = "" Then
        Err.Clear
        Set f = model.FeatureManager.InsertStructuralWeldment4(path, 1, False, grps)
    End If
    On Error GoTo fail
    If f Is Nothing Then
        TestProfile = "SOLIDWORKS wouldn't insert it as a structural member"
    Else
        bodies = model.GetBodies2(0, True)
        If Not IsArray(bodies) Then TestProfile = "the structural member made no solid body"
    End If
done:
    On Error Resume Next
    If Not model Is Nothing Then swApp.CloseDoc model.GetTitle
    gStep = keepStep
    Exit Function
fail:
    TestProfile = "error " & Err.Number & " at " & gStep & ": " & Err.Description
    Resume done
End Function

' Records a test failure for the batch summary
Private Sub NoteTest(ByVal what As String, ByVal res As String)
    If res = "" Then Exit Sub
    gTestFail = gTestFail + 1
    If gTestFirst = "" Then gTestFirst = what & ": " & res
End Sub

'===============================================================================
' Batch
'===============================================================================
' Types covered by a scope: 1 = this type, 2 = its region, 3 = everything
Private Function BatchTypes(ByVal ti As Integer, ByVal scope As Integer) As Variant
    Dim i As Integer, out As String
    For i = 0 To gNT - 1
        If scope = 3 Or i = ti Or (scope = 2 And gHdr(i)(1) = gHdr(ti)(1)) Then out = out & " " & i
    Next i
    BatchTypes = Split(Mid(out, 2), " ")
End Function

Private Function BatchCount(ByVal ti As Integer, ByVal scope As Integer) As Long
    Dim t As Variant, tps As Variant
    tps = BatchTypes(ti, scope)
    For Each t In tps
        BatchCount = BatchCount + UBound(gSizes(CInt(t))) + 1
    Next t
End Function

Private Function BatchWhere(ByVal ti As Integer, ByVal scope As Integer) As String
    Select Case scope
        Case 1
            If gConfig Then
                BatchWhere = RegionFolder(Hdr(ti, "region")) & "\" & SafeName(Hdr(ti, "folder")) & ".SLDLFP"
            Else
                BatchWhere = RegionFolder(Hdr(ti, "region")) & "\" & SafeName(Hdr(ti, "folder"))
            End If
        Case 2: BatchWhere = RegionFolder(Hdr(ti, "region")) & "\ (every type)"
        Case Else: BatchWhere = "every standard folder (every type)"
    End Select
End Function

Private Sub RunBatch(ByVal ti As Integer, ByVal scope As Integer, ByVal root As String)
    Dim t As Variant, si As Integer, sp As PSpec, nOK As Long, nRep As Long, nSkip As Long
    Dim nBad As Long, nRO As Long, nFail As Long, tps As Variant, unitWord As String
    root = Trim(Replace(root, Chr(34), ""))
    gFirstErr = "": gTestFail = 0: gTestFirst = ""
    tps = BatchTypes(ti, scope)
    For Each t In tps
        If gConfig Then
            Select Case BuildConfigured(CInt(t), ti, root, nBad)
                Case 1: nOK = nOK + 1
                Case 3: nRep = nRep + 1
                Case 0: nSkip = nSkip + 1
                Case 2: ' no valid sizes: counted in nBad
                Case 4: nRO = nRO + 1
                Case Else: nFail = nFail + 1
            End Select
        Else
            For si = 0 To UBound(gSizes(CInt(t)))
                If GetSpec(CInt(t), si, sp) Then
                    If CInt(t) = ti And gBatchGrade <> "" Then sp.grade = gBatchGrade
                    Select Case BuildAndSave(sp, root)
                        Case 1: nOK = nOK + 1
                        Case 3: nRep = nRep + 1
                        Case 0: nSkip = nSkip + 1
                        Case 2: nBad = nBad + 1
                        Case 4: nRO = nRO + 1
                        Case Else: nFail = nFail + 1
                    End Select
                End If
            Next si
        End If
    Next t
    unitWord = IIf(gConfig, " files", "")
    MsgBox "Batch complete." & vbCrLf & _
        "Created" & unitWord & ": " & nOK & vbCrLf & _
        IIf(gOverwrite, "Replaced: " & nRep & vbCrLf & _
            "Not replaced (file is read-only - checked in to PDM?): " & nRO & vbCrLf, _
            "Skipped (already exist): " & nSkip & vbCrLf) & _
        "Sizes skipped (dimensions don't make a valid outline): " & nBad & vbCrLf & _
        "Failed: " & nFail & _
        IIf(gTest, vbCrLf & "Failed the structural member test: " & gTestFail, "") & _
        IIf(gFirstErr <> "", vbCrLf & vbCrLf & "First failure:" & vbCrLf & gFirstErr, "") & _
        IIf(gTestFirst <> "", vbCrLf & vbCrLf & "First test failure:" & vbCrLf & gTestFirst, "") & vbCrLf & vbCrLf & _
        "Add " & root & " to Tools > Options > File Locations > Weldment Profiles if it isn't there yet.", _
        IIf(nFail > 0 Or nRO > 0 Or gTestFail > 0, vbExclamation, vbInformation), APP_TITLE
End Sub

' 1 created, 3 replaced, 0 skipped (exists), 2 not valid, 4 read-only, -1 failed
Private Function BuildAndSave(sp As PSpec, ByVal root As String) As Integer
    Dim folder As String, path As String, model As Object, existed As Boolean, msg As String
    folder = TypeFolder(root, sp.ti)
    path = folder & FileStem(sp, "") & ".SLDLFP"
    existed = FileExists(path)
    If existed And Not gOverwrite Then BuildAndSave = 0: Exit Function
    If ValidateSpec(sp) <> "" Then BuildAndSave = 2: Exit Function
    If existed Then
        If FileReadOnly(path) Then BuildAndSave = 4: Exit Function
        If IsOpenDoc(path) Then gStep = "replace (the file is open in SOLIDWORKS)": GoTo fail
    End If
    If Not MakeFolders(folder) Then gStep = "create folder " & folder: GoTo fail

    On Error GoTo fail
    Set model = BuildProfile(sp)
    msg = SaveProfile(model, path)
    If msg <> "" Then gStep = msg: GoTo fail
    swApp.CloseDoc model.GetTitle
    Set model = Nothing
    If gTest Then NoteTest Hdr(sp.ti, "folder") & " " & sp.label, TestProfile(path, "")
    BuildAndSave = IIf(existed, 3, 1)
    Exit Function
fail:
    If gFirstErr = "" Then
        gFirstErr = Hdr(sp.ti, "folder") & " " & sp.label & vbCrLf & "Step: " & gStep
        If Err.Number <> 0 Then gFirstErr = gFirstErr & vbCrLf & "Error " & Err.Number & ": " & Err.Description
    End If
    On Error Resume Next
    If Not model Is Nothing Then swApp.CloseDoc model.GetTitle
    BuildAndSave = -1
End Function

' One file per type, each size a configuration (experimental). Every size is
' its own sketch, suppressed in every configuration but its own.
' Codes as BuildAndSave; nBad counts sizes left out.
Private Function BuildConfigured(ByVal ti As Integer, ByVal selTi As Integer, ByVal root As String, _
                                 nBad As Long) As Integer
    Dim path As String, model As Object, existed As Boolean, msg As String, si As Integer, n As Integer
    Dim sps() As PSpec, sp As PSpec, feats() As Object, names() As String, i As Integer, cfgObj As Object
    path = ConfigPath(root, ti)
    existed = FileExists(path)
    If existed And Not gOverwrite Then BuildConfigured = 0: Exit Function
    If existed Then
        If FileReadOnly(path) Then BuildConfigured = 4: Exit Function
        If IsOpenDoc(path) Then gStep = "replace (the file is open in SOLIDWORKS)": GoTo fail
    End If
    n = 0
    ReDim sps(UBound(gSizes(ti)) + 1)
    For si = 0 To UBound(gSizes(ti))
        If GetSpec(ti, si, sp) Then
            If ti = selTi And gBatchGrade <> "" Then sp.grade = gBatchGrade
            If ValidateSpec(sp) = "" Then sps(n) = sp: n = n + 1 Else nBad = nBad + 1
        End If
    Next si
    If n = 0 Then BuildConfigured = 2: Exit Function
    If Not MakeFolders(Left(path, InStrRev(path, "\"))) Then gStep = "create folder for " & path: GoTo fail

    On Error GoTo fail
    Set model = NewPart()
    ReDim feats(n - 1): ReDim names(n - 1)
    For i = 0 To n - 1
        names(i) = UniqueName(names, i, sps(i).fileName)
        Set feats(i) = DrawProfile(model, sps(i), "Profile " & names(i))
    Next i
    gStep = "configurations"
    Set cfgObj = model.GetActiveConfiguration
    cfgObj.Name = names(0)
    For i = 1 To n - 1
        Set cfgObj = model.AddConfiguration3(names(i), "", "", 0)
        If cfgObj Is Nothing Then Err.Raise vbObjectError + 720, , "Could not add configuration " & names(i)
    Next i
    For i = 0 To n - 1
        feats(i).SetSuppression2 0, 2, Empty                      ' suppressed everywhere...
        feats(i).SetSuppression2 1, 3, Array(names(i))            ' ...except its own size
    Next i
    gStep = "custom properties"
    ApplyProperties model, sps(0)                                 ' file-level defaults
    For i = 0 To n - 1
        ApplyProperties model, sps(i), names(i)
    Next i
    model.ShowConfiguration2 names(0)
    model.ForceRebuild3 False
    msg = SaveProfile(model, path, feats)
    If msg <> "" Then gStep = msg: GoTo fail
    swApp.CloseDoc model.GetTitle
    Set model = Nothing
    If gTest Then
        For i = 0 To n - 1
            NoteTest SafeName(Hdr(ti, "folder")) & ".SLDLFP, configuration " & names(i), TestProfile(path, names(i))
        Next i
    End If
    BuildConfigured = IIf(existed, 3, 1)
    Exit Function
fail:
    If gFirstErr = "" Then
        gFirstErr = path & vbCrLf & "Step: " & gStep
        If Err.Number <> 0 Then gFirstErr = gFirstErr & vbCrLf & "Error " & Err.Number & ": " & Err.Description
    End If
    On Error Resume Next
    If Not model Is Nothing Then swApp.CloseDoc model.GetTitle
    BuildConfigured = -1
End Function

' Configuration names must be unique: adds _2, _3 ... if needed
Private Function UniqueName(names() As String, ByVal upTo As Integer, ByVal want As String) As String
    Dim i As Integer, k As Integer, cand As String, clash As Boolean
    want = Replace(SafeName(want), "@", "-")
    cand = want: k = 1
    Do
        clash = False
        For i = 0 To upTo - 1
            If LCase(names(i)) = LCase(cand) Then clash = True: Exit For
        Next i
        If Not clash Then Exit Do
        k = k + 1: cand = want & "_" & k
    Loop
    UniqueName = cand
End Function

'===============================================================================
' CSV catalogue: your own sizes and types
'   Lines starting with ' or // are comments. Fields are separated by commas,
'   or by semicolons if the line has any (then a comma in a number is read as
'   the decimal point). Fields with commas can be in double quotes.
'   #TYPE,key,region,label,folder,standard,grade,shape,unit,prefix
'       defines a type (shape: one of the shapes below, unit: mm or in).
'       A key that already exists adds to that type instead.
'   key,size label,file name,value1,value2,...
'       one size, values in the shape's order (see ShapeKeys) and the type's
'       unit. A blank file name uses the label.
'===============================================================================
Private Sub LoadCSV(ByVal path As String)
    Dim fn As Integer, txt As String, lines As Variant, i As Long, ln As String, dl As String
    Dim f As Variant, ti As Integer, keys As Variant, need As Integer, k As Integer, vals As String
    Dim nAdd As Long, nNew As Integer, nBadL As Long, firstBad As String, v As String, ok As Boolean
    Dim tmp As Variant, lab As String, fil As String, nRepl As Long
    gCsvReport = ""
    path = Trim(Replace(path, Chr(34), ""))
    If path = "" Then Exit Sub
    If Not FileExists(path) Then gCsvReport = "CSV not found: " & path: Exit Sub
    On Error GoTo readFail
    fn = FreeFile
    Open path For Binary Access Read As #fn
    txt = Space$(LOF(fn))
    Get #fn, , txt
    Close #fn
    On Error GoTo 0
    If Left(txt, 3) = Chr(239) & Chr(187) & Chr(191) Then txt = Mid(txt, 4)       ' UTF-8 mark
    txt = Replace(Replace(txt, vbCrLf, vbLf), vbCr, vbLf)
    lines = Split(txt, vbLf)
    For i = 0 To UBound(lines)
        ln = Trim(lines(i))
        If ln = "" Or Left(ln, 1) = "'" Or Left(ln, 2) = "//" Then GoTo nextLine
        dl = IIf(InStr(ln, ";") > 0, ";", ",")
        f = SplitCSV(ln, dl)
        If UCase(f(0)) = "#TYPE" Then
            If UBound(f) < 8 Then CsvBad nBadL, firstBad, i, "a #TYPE line needs key, region, label, folder, standard, grade, shape, unit": GoTo nextLine
            If TypeIndex(CStr(f(1))) >= 0 Then GoTo nextLine
            If Not ShapeOK(CStr(f(7))) Then CsvBad nBadL, firstBad, i, "unknown shape '" & f(7) & "'": GoTo nextLine
            If f(8) <> "mm" And f(8) <> "in" Then CsvBad nBadL, firstBad, i, "unit must be mm or in": GoTo nextLine
            If f(1) = "" Or f(2) = "" Or f(4) = "" Then CsvBad nBadL, firstBad, i, "key, region and folder can't be blank": GoTo nextLine
            ReDim Preserve gHdr(gNT): ReDim Preserve gSizes(gNT)
            gHdr(gNT) = Array(CStr(f(1)), CStr(f(2)), CStr(f(3)), CStr(f(4)), CStr(f(5)), CStr(f(6)), _
                              CStr(f(7)), CStr(f(8)), IIf(UBound(f) >= 9, CStr(f(9)), ""))
            gSizes(gNT) = Array()
            gNT = gNT + 1: nNew = nNew + 1
        Else
            ti = TypeIndex(CStr(f(0)))
            If ti < 0 Then CsvBad nBadL, firstBad, i, "type '" & f(0) & "' isn't defined (add a #TYPE line first)": GoTo nextLine
            keys = ShapeKeys(Hdr(ti, "shape"))
            need = UBound(keys) + 1 + (keys(UBound(keys)) = "ins")        ' insulation is optional
            If UBound(f) - 2 < need Then CsvBad nBadL, firstBad, i, "needs " & need & " values (" & Join(keys, " ") & ")": GoTo nextLine
            lab = Replace(CStr(f(1)), "~", "-")
            If lab = "" Then CsvBad nBadL, firstBad, i, "size label is blank": GoTo nextLine
            fil = SafeName(Replace(CStr(f(2)), "~", "-"))
            If fil = "" Then fil = SafeName(lab)
            vals = "": ok = True
            For k = 0 To UBound(keys)
                If k + 3 <= UBound(f) Then v = Trim(f(k + 3)) Else v = "0"
                If dl = ";" Then v = Replace(v, ",", ".")
                If Not IsNum(v) Then ok = False
                vals = vals & IIf(k = 0, "", ",") & v
            Next k
            If Not ok Then CsvBad nBadL, firstBad, i, "a value isn't a number": GoTo nextLine
            tmp = gSizes(ti)
            For k = 0 To UBound(tmp)                                    ' same label = replace it
                If Split(tmp(k), "~")(0) = lab Then Exit For
            Next k
            If k > UBound(tmp) Then
                ReDim Preserve tmp(k)
                nAdd = nAdd + 1
            Else
                nRepl = nRepl + 1
            End If
            tmp(k) = lab & "~" & fil & "~" & vals
            gSizes(ti) = tmp
        End If
nextLine:
    Next i
    gCsvReport = "CSV: " & nAdd & " sizes added" & IIf(nRepl > 0, ", " & nRepl & " changed", "") & _
                 IIf(nNew > 0, ", " & nNew & " new types", "") & _
                 IIf(nBadL > 0, ", " & nBadL & " lines skipped (" & firstBad & ")", "")
    Exit Sub
readFail:
    gCsvReport = "Couldn't read " & path & ": " & Err.Description
End Sub

Private Sub CsvBad(nBadL As Long, firstBad As String, ByVal i As Long, ByVal why As String)
    nBadL = nBadL + 1
    If firstBad = "" Then firstBad = "line " & i + 1 & ": " & why
End Sub

' Splits one CSV line; double quotes protect delimiters ("" = a quote)
Private Function SplitCSV(ByVal ln As String, ByVal dl As String) As Variant
    Dim out() As String, n As Integer, i As Long, ch As String, inQ As Boolean, cur As String
    ReDim out(0)
    For i = 1 To Len(ln)
        ch = Mid(ln, i, 1)
        If inQ Then
            If ch = """" Then
                If Mid(ln, i + 1, 1) = """" Then cur = cur & """": i = i + 1 Else inQ = False
            Else
                cur = cur & ch
            End If
        ElseIf ch = """" Then
            inQ = True
        ElseIf ch = dl Then
            out(n) = Trim(cur): cur = "": n = n + 1: ReDim Preserve out(n)
        Else
            cur = cur & ch
        End If
    Next i
    out(n) = Trim(cur)
    SplitCSV = out
End Function

Private Function IsNum(ByVal s As String) As Boolean
    Dim i As Integer, ch As String, digits As Boolean
    If s = "" Then Exit Function
    For i = 1 To Len(s)
        ch = Mid(s, i, 1)
        If ch Like "#" Then
            digits = True
        ElseIf InStr(".-+eE", ch) = 0 Then
            Exit Function
        End If
    Next i
    IsNum = digits
End Function

Private Function TypeIndex(ByVal key As String) As Integer
    Dim i As Integer
    TypeIndex = -1
    For i = 0 To gNT - 1
        If LCase(gHdr(i)(0)) = LCase(key) Then TypeIndex = i: Exit Function
    Next i
End Function

Private Function CsvField(ByVal s As String) As String
    If InStr(s, ",") > 0 Or InStr(s, """") > 0 Then
        CsvField = """" & Replace(s, """", """""") & """"
    Else
        CsvField = s
    End If
End Function

' --- used by the window ---
Public Function PG_CSVPath() As String
    PG_CSVPath = GetSetting(REG_APP, "Paths", "ExtraCSV", "")
End Function

' Remembers the CSV, reloads the catalogue, returns what happened
Public Function PG_LoadCSV(ByVal path As String) As String
    path = Trim(Replace(path, Chr(34), ""))
    SaveSetting REG_APP, "Paths", "ExtraCSV", path
    gLoaded = False
    LoadCatalog
    PG_LoadCSV = gCsvReport
End Function

Public Function PG_CSVReport() As String
    LoadCatalog
    PG_CSVReport = gCsvReport
End Function

' Writes the whole catalogue (built-in + CSV) as a CSV you can edit and load
Public Function PG_ExportCSV(ByVal path As String) As String
    Dim fn As Integer, ti As Integer, si As Integer, parts As Variant, h As Variant, sh As Variant
    path = Trim(Replace(path, Chr(34), ""))
    If path = "" Then Exit Function
    LoadCatalog
    On Error GoTo fail
    fn = FreeFile
    Open path For Output As #fn
    Print #fn, "' Profile Generator catalogue. Load it (or a copy) with 'Extra sizes CSV' in the window:"
    Print #fn, "' rows with an existing type key and size label replace that size, new labels add sizes."
    Print #fn, "' #TYPE,key,region,label,folder,standard,grade,shape,unit,description prefix"
    Print #fn, "' key,size label,file name,values in the shape's order and the type's unit"
    Print #fn, "' A new key needs its own #TYPE line first. Delete the rows you don't change."
    For Each sh In Array("CHS", "RHS", "I", "IT", "C", "T", "L", "LCF", "CCF", "LC", "LZ", "STRUT", "STRUT2", _
                         "TSLOT", "FLAT", "RBAR", "SBAR", "TIMBER", "DUCTC", "DUCTR", "DUCTO")
        Print #fn, "' shape " & sh & ": " & Join(ShapeKeys(CStr(sh)), " ")
    Next sh
    For ti = 0 To gNT - 1
        h = gHdr(ti)
        Print #fn, "#TYPE," & CsvField(CStr(h(0))) & "," & CsvField(CStr(h(1))) & "," & CsvField(CStr(h(2))) & "," & _
                   CsvField(CStr(h(3))) & "," & CsvField(CStr(h(4))) & "," & CsvField(CStr(h(5))) & "," & _
                   h(6) & "," & h(7) & "," & CsvField(CStr(h(8)))
        For si = 0 To UBound(gSizes(ti))
            parts = Split(gSizes(ti)(si), "~")
            Print #fn, CsvField(CStr(h(0))) & "," & CsvField(CStr(parts(0))) & "," & CsvField(CStr(parts(1))) & "," & parts(2)
        Next si
    Next ti
    Close #fn
    Exit Function
fail:
    PG_ExportCSV = "Couldn't write " & path & ": " & Err.Description
    On Error Resume Next
    Close #fn
End Function

'===============================================================================
' Helpers (shared style with the fastener and bearing macros)
'===============================================================================
' Creates a folder and any missing parents. True if it exists afterwards.
Private Function MakeFolders(ByVal folder As String) As Boolean
    Dim parts As Variant, i As Integer, p As String
    If Right(folder, 1) = "\" Then folder = Left(folder, Len(folder) - 1)
    If FolderOK(folder) Then MakeFolders = True: Exit Function
    parts = Split(folder, "\")
    On Error Resume Next
    For i = 0 To UBound(parts)
        p = p & parts(i)
        If i > 0 Or Left(folder, 2) <> "\\" Then
            If Not FolderOK(p) And Right(p, 1) <> ":" Then MkDir p
        End If
        p = p & "\"
    Next i
    On Error GoTo 0
    MakeFolders = FolderOK(folder)
End Function

Private Function GetPartTemplate() As String
    Dim tpl As String
    If TemplateOK(gTemplate) Then GetPartTemplate = gTemplate: Exit Function
    tpl = PG_Template()
    Do While Not TemplateOK(tpl)
        tpl = InputBox("Couldn't find a usable part template at:" & vbCrLf & _
            IIf(tpl = "", "(none set)", tpl) & vbCrLf & vbCrLf & _
            "Paste the full path to a part template (.prtdot), e.g." & vbCrLf & _
            "C:\ProgramData\SOLIDWORKS\SOLIDWORKS 2024\templates\Part.prtdot", _
            APP_TITLE & " - Part Template", tpl)
        If tpl = "" Then Exit Function
        tpl = Replace(tpl, Chr(34), "")
    Loop
    gTemplate = tpl
    SaveSetting REG_APP, "Paths", "Template", tpl
    GetPartTemplate = tpl
End Function

Private Function GetBasePlane(model As Object, ByVal idx As Integer) As Object
    ' Template-language independent: 1 = Front, 2 = Top, 3 = Right
    Dim f As Object, n As Integer
    Set f = model.FirstFeature
    Do While Not f Is Nothing
        If f.GetTypeName2 = "RefPlane" Then
            n = n + 1
            If n = idx Then Set GetBasePlane = f: Exit Function
        End If
        Set f = f.GetNextFeature
    Loop
End Function

Private Sub StartSketch(model As Object, plane As Object)
    If plane Is Nothing Then Err.Raise vbObjectError + 716, , "Base plane not found in template"
    model.ClearSelection2 True
    plane.Select2 False, 0
    model.SketchManager.InsertSketch True
    model.SketchManager.AddToDB = True       ' no snapping / inference
End Sub

Private Sub MergeCoincident(model As Object, segs() As Object)
    Dim pts() As Object, n As Integer, a As Integer, b As Integer
    n = UBound(segs) + 1
    ReDim pts(2 * n - 1)
    On Error Resume Next
    For a = 0 To n - 1
        Set pts(2 * a) = segs(a).GetStartPoint2
        Set pts(2 * a + 1) = segs(a).GetEndPoint2
    Next a
    For a = 0 To 2 * n - 1
        For b = a + 1 To 2 * n - 1
            If (a \ 2) <> (b \ 2) Then
                If Abs(pts(a).X - pts(b).X) < 0.000000001 And Abs(pts(a).Y - pts(b).Y) < 0.000000001 Then
                    MergePoints model, pts(a), pts(b)
                End If
            End If
        Next b
    Next a
End Sub

Private Sub MergePoints(model As Object, p1 As Object, p2 As Object)
    On Error Resume Next
    model.ClearSelection2 True
    p1.Select4 False, Nothing
    p2.Select4 True, Nothing
    model.SketchAddConstraints "sgMERGEPOINTS"
    model.ClearSelection2 True
End Sub

Private Function FolderOK(ByVal folder As String) As Boolean
    folder = Trim(Replace(folder, Chr(34), ""))
    If folder = "" Then Exit Function
    If Len(folder) > 3 And Right(folder, 1) = "\" Then folder = Left(folder, Len(folder) - 1)
    On Error Resume Next
    FolderOK = ((GetAttr(folder) And vbDirectory) <> 0)
    If Err.Number <> 0 Then                              ' e.g. a network share root
        Err.Clear
        FolderOK = (Dir(folder & "\*", vbDirectory) <> "")
    End If
End Function

Private Function TemplateOK(ByVal tpl As String) As Boolean
    If LCase(Right(tpl, 7)) <> ".prtdot" Then Exit Function
    TemplateOK = FileExists(tpl)
End Function

' Read-only and hidden files included (PDM vault files are read-only)
Private Function FileExists(ByVal path As String) As Boolean
    If Trim(path) = "" Then Exit Function
    On Error Resume Next
    FileExists = ((GetAttr(path) And vbDirectory) = 0)
    If Err.Number <> 0 Then FileExists = False
End Function

Private Function FileReadOnly(ByVal path As String) As Boolean
    On Error Resume Next
    FileReadOnly = ((GetAttr(path) And vbReadOnly) <> 0)
End Function

Private Function IsOpenDoc(ByVal path As String) As Boolean
    Dim doc As Object
    On Error Resume Next
    Set doc = swApp.GetOpenDocumentByName(path)
    IsOpenDoc = Not (doc Is Nothing)
End Function

' Numbers for text: always a "." decimal point, whatever the Windows locale
Private Function Fmt(ByVal x As Double) As String
    Fmt = Replace(Format(x, "0.0##"), ",", ".")
End Function

'===============================================================================
' Catalogue data
'===============================================================================
' Generated catalogue, one function per type: a header line
'   #key|region|label|folder|standard|grade|shape|unit|description prefix
' then its sizes: label~file name~values (in the type's unit).
Private Function CatalogText() As String
    CatalogText = Cat0() & Cat1() & Cat2() & Cat3() & Cat4() & Cat5() & Cat6() & Cat7() & Cat8() & Cat9() & Cat10() & Cat11() & Cat12() & Cat13() & Cat14() & Cat15() & Cat16() & Cat17() & Cat18() & Cat19()
    CatalogText = CatalogText & Cat20() & Cat21() & Cat22() & Cat23() & Cat24() & Cat25() & Cat26() & Cat27() & Cat28() & Cat29() & Cat30() & Cat31() & Cat32() & Cat33() & Cat34() & Cat35() & Cat36() & Cat37() & Cat38() & Cat39()
    CatalogText = CatalogText & Cat40() & Cat41() & Cat42() & Cat43() & Cat44() & Cat45() & Cat46() & Cat47() & Cat48() & Cat49() & Cat50() & Cat51() & Cat52() & Cat53() & Cat54() & Cat55() & Cat56() & Cat57() & Cat58() & Cat59()
    CatalogText = CatalogText & Cat60() & Cat61() & Cat62() & Cat63() & Cat64() & Cat65() & Cat66() & Cat67() & Cat68() & Cat69() & Cat70() & Cat71() & Cat72() & Cat73() & Cat74() & Cat75() & Cat76() & Cat77() & Cat78() & Cat79()
    CatalogText = CatalogText & Cat80() & Cat81() & Cat82() & Cat83() & Cat84() & Cat85() & Cat86() & Cat87()
End Function

Private Function Cat0() As String
    Dim s As String
    s = s & "#AU_CHS|Australia (AS/NZS)|CHS - circular hollow section|CHS|AS/NZS 1163|C350L0|CHS|mm|CHS" & vbLf
    s = s & "26.9 x 2.0~26.9x2.0~26.9,2" & vbLf
    s = s & "26.9 x 2.3~26.9x2.3~26.9,2.3" & vbLf
    s = s & "26.9 x 2.6~26.9x2.6~26.9,2.6" & vbLf
    s = s & "26.9 x 3.2~26.9x3.2~26.9,3.2" & vbLf
    s = s & "33.7 x 2.0~33.7x2.0~33.7,2" & vbLf
    s = s & "33.7 x 2.6~33.7x2.6~33.7,2.6" & vbLf
    s = s & "33.7 x 3.2~33.7x3.2~33.7,3.2" & vbLf
    s = s & "33.7 x 4.0~33.7x4.0~33.7,4" & vbLf
    s = s & "42.4 x 2.0~42.4x2.0~42.4,2" & vbLf
    s = s & "42.4 x 2.6~42.4x2.6~42.4,2.6" & vbLf
    s = s & "42.4 x 3.2~42.4x3.2~42.4,3.2" & vbLf
    s = s & "42.4 x 4.0~42.4x4.0~42.4,4" & vbLf
    s = s & "48.3 x 2.3~48.3x2.3~48.3,2.3" & vbLf
    s = s & "48.3 x 2.9~48.3x2.9~48.3,2.9" & vbLf
    s = s & "48.3 x 3.2~48.3x3.2~48.3,3.2" & vbLf
    s = s & "48.3 x 4.0~48.3x4.0~48.3,4" & vbLf
    s = s & "60.3 x 2.3~60.3x2.3~60.3,2.3" & vbLf
    s = s & "60.3 x 2.9~60.3x2.9~60.3,2.9" & vbLf
    s = s & "60.3 x 3.6~60.3x3.6~60.3,3.6" & vbLf
    s = s & "60.3 x 4.5~60.3x4.5~60.3,4.5" & vbLf
    s = s & "76.1 x 2.3~76.1x2.3~76.1,2.3" & vbLf
    s = s & "76.1 x 3.2~76.1x3.2~76.1,3.2" & vbLf
    s = s & "76.1 x 3.6~76.1x3.6~76.1,3.6" & vbLf
    s = s & "76.1 x 4.5~76.1x4.5~76.1,4.5" & vbLf
    s = s & "88.9 x 2.6~88.9x2.6~88.9,2.6" & vbLf
    s = s & "88.9 x 3.2~88.9x3.2~88.9,3.2" & vbLf
    s = s & "88.9 x 4.0~88.9x4.0~88.9,4" & vbLf
    s = s & "88.9 x 5.0~88.9x5.0~88.9,5" & vbLf
    s = s & "88.9 x 5.5~88.9x5.5~88.9,5.5" & vbLf
    s = s & "101.6 x 3.2~101.6x3.2~101.6,3.2" & vbLf
    s = s & "101.6 x 4.0~101.6x4.0~101.6,4" & vbLf
    s = s & "101.6 x 5.0~101.6x5.0~101.6,5" & vbLf
    s = s & "114.3 x 3.2~114.3x3.2~114.3,3.2" & vbLf
    s = s & "114.3 x 3.6~114.3x3.6~114.3,3.6" & vbLf
    s = s & "114.3 x 4.5~114.3x4.5~114.3,4.5" & vbLf
    s = s & "114.3 x 4.8~114.3x4.8~114.3,4.8" & vbLf
    s = s & "114.3 x 5.4~114.3x5.4~114.3,5.4" & vbLf
    s = s & "114.3 x 6.0~114.3x6.0~114.3,6" & vbLf
    s = s & "139.7 x 3.0~139.7x3.0~139.7,3" & vbLf
    s = s & "139.7 x 3.5~139.7x3.5~139.7,3.5" & vbLf
    s = s & "139.7 x 5.0~139.7x5.0~139.7,5" & vbLf
    s = s & "139.7 x 5.4~139.7x5.4~139.7,5.4" & vbLf
    s = s & "139.7 x 6.0~139.7x6.0~139.7,6" & vbLf
    s = s & "165.1 x 3.0~165.1x3.0~165.1,3" & vbLf
    s = s & "165.1 x 3.5~165.1x3.5~165.1,3.5" & vbLf
    s = s & "165.1 x 5.0~165.1x5.0~165.1,5" & vbLf
    s = s & "165.1 x 5.4~165.1x5.4~165.1,5.4" & vbLf
    s = s & "165.1 x 6.0~165.1x6.0~165.1,6" & vbLf
    s = s & "219.1 x 4.8~219.1x4.8~219.1,4.8" & vbLf
    s = s & "219.1 x 6.4~219.1x6.4~219.1,6.4" & vbLf
    s = s & "219.1 x 8.2~219.1x8.2~219.1,8.2" & vbLf
    s = s & "273.1 x 4.8~273.1x4.8~273.1,4.8" & vbLf
    s = s & "273.1 x 6.4~273.1x6.4~273.1,6.4" & vbLf
    s = s & "273.1 x 9.3~273.1x9.3~273.1,9.3" & vbLf
    s = s & "323.9 x 6.4~323.9x6.4~323.9,6.4" & vbLf
    s = s & "323.9 x 9.5~323.9x9.5~323.9,9.5" & vbLf
    s = s & "323.9 x 12.7~323.9x12.7~323.9,12.7" & vbLf
    Cat0 = s
End Function

Private Function Cat1() As String
    Dim s As String
    s = s & "#AU_SHS|Australia (AS/NZS)|SHS - square hollow section|SHS|AS/NZS 1163|C350L0|RHS|mm|SHS" & vbLf
    s = s & "20 x 20 x 1.6~20x20x1.6~20,20,1.6,3.2,1.6" & vbLf
    s = s & "20 x 20 x 2.0~20x20x2.0~20,20,2,4,2" & vbLf
    s = s & "25 x 25 x 1.6~25x25x1.6~25,25,1.6,3.2,1.6" & vbLf
    s = s & "25 x 25 x 2.0~25x25x2.0~25,25,2,4,2" & vbLf
    s = s & "25 x 25 x 2.5~25x25x2.5~25,25,2.5,5,2.5" & vbLf
    s = s & "25 x 25 x 3.0~25x25x3.0~25,25,3,6,3" & vbLf
    s = s & "30 x 30 x 1.6~30x30x1.6~30,30,1.6,3.2,1.6" & vbLf
    s = s & "30 x 30 x 2.0~30x30x2.0~30,30,2,4,2" & vbLf
    s = s & "30 x 30 x 2.5~30x30x2.5~30,30,2.5,5,2.5" & vbLf
    s = s & "30 x 30 x 3.0~30x30x3.0~30,30,3,6,3" & vbLf
    s = s & "35 x 35 x 1.6~35x35x1.6~35,35,1.6,3.2,1.6" & vbLf
    s = s & "35 x 35 x 2.0~35x35x2.0~35,35,2,4,2" & vbLf
    s = s & "35 x 35 x 2.5~35x35x2.5~35,35,2.5,5,2.5" & vbLf
    s = s & "35 x 35 x 3.0~35x35x3.0~35,35,3,6,3" & vbLf
    s = s & "40 x 40 x 1.6~40x40x1.6~40,40,1.6,3.2,1.6" & vbLf
    s = s & "40 x 40 x 2.0~40x40x2.0~40,40,2,4,2" & vbLf
    s = s & "40 x 40 x 2.5~40x40x2.5~40,40,2.5,5,2.5" & vbLf
    s = s & "40 x 40 x 3.0~40x40x3.0~40,40,3,6,3" & vbLf
    s = s & "40 x 40 x 4.0~40x40x4.0~40,40,4,10,6" & vbLf
    s = s & "50 x 50 x 1.6~50x50x1.6~50,50,1.6,3.2,1.6" & vbLf
    s = s & "50 x 50 x 2.0~50x50x2.0~50,50,2,4,2" & vbLf
    s = s & "50 x 50 x 2.5~50x50x2.5~50,50,2.5,5,2.5" & vbLf
    s = s & "50 x 50 x 3.0~50x50x3.0~50,50,3,6,3" & vbLf
    s = s & "50 x 50 x 4.0~50x50x4.0~50,50,4,10,6" & vbLf
    s = s & "50 x 50 x 5.0~50x50x5.0~50,50,5,12.5,7.5" & vbLf
    s = s & "50 x 50 x 6.0~50x50x6.0~50,50,6,15,9" & vbLf
    s = s & "65 x 65 x 2.0~65x65x2.0~65,65,2,4,2" & vbLf
    s = s & "65 x 65 x 2.5~65x65x2.5~65,65,2.5,5,2.5" & vbLf
    s = s & "65 x 65 x 3.0~65x65x3.0~65,65,3,6,3" & vbLf
    s = s & "65 x 65 x 4.0~65x65x4.0~65,65,4,10,6" & vbLf
    s = s & "65 x 65 x 5.0~65x65x5.0~65,65,5,12.5,7.5" & vbLf
    s = s & "65 x 65 x 6.0~65x65x6.0~65,65,6,15,9" & vbLf
    s = s & "75 x 75 x 2.5~75x75x2.5~75,75,2.5,5,2.5" & vbLf
    s = s & "75 x 75 x 3.0~75x75x3.0~75,75,3,6,3" & vbLf
    s = s & "75 x 75 x 3.5~75x75x3.5~75,75,3.5,8.75,5.25" & vbLf
    s = s & "75 x 75 x 4.0~75x75x4.0~75,75,4,10,6" & vbLf
    s = s & "75 x 75 x 5.0~75x75x5.0~75,75,5,12.5,7.5" & vbLf
    s = s & "75 x 75 x 6.0~75x75x6.0~75,75,6,15,9" & vbLf
    s = s & "89 x 89 x 3.5~89x89x3.5~89,89,3.5,8.75,5.25" & vbLf
    s = s & "89 x 89 x 5.0~89x89x5.0~89,89,5,12.5,7.5" & vbLf
    s = s & "89 x 89 x 6.0~89x89x6.0~89,89,6,15,9" & vbLf
    s = s & "100 x 100 x 3.0~100x100x3.0~100,100,3,6,3" & vbLf
    s = s & "100 x 100 x 4.0~100x100x4.0~100,100,4,10,6" & vbLf
    s = s & "100 x 100 x 5.0~100x100x5.0~100,100,5,12.5,7.5" & vbLf
    s = s & "100 x 100 x 6.0~100x100x6.0~100,100,6,15,9" & vbLf
    s = s & "100 x 100 x 9.0~100x100x9.0~100,100,9,22.5,13.5" & vbLf
    s = s & "125 x 125 x 4.0~125x125x4.0~125,125,4,10,6" & vbLf
    s = s & "125 x 125 x 5.0~125x125x5.0~125,125,5,12.5,7.5" & vbLf
    s = s & "125 x 125 x 6.0~125x125x6.0~125,125,6,15,9" & vbLf
    s = s & "125 x 125 x 9.0~125x125x9.0~125,125,9,22.5,13.5" & vbLf
    s = s & "150 x 150 x 5.0~150x150x5.0~150,150,5,12.5,7.5" & vbLf
    s = s & "150 x 150 x 6.0~150x150x6.0~150,150,6,15,9" & vbLf
    s = s & "150 x 150 x 9.0~150x150x9.0~150,150,9,22.5,13.5" & vbLf
    s = s & "150 x 150 x 10.0~150x150x10.0~150,150,10,25,15" & vbLf
    s = s & "200 x 200 x 5.0~200x200x5.0~200,200,5,12.5,7.5" & vbLf
    s = s & "200 x 200 x 6.0~200x200x6.0~200,200,6,15,9" & vbLf
    s = s & "200 x 200 x 9.0~200x200x9.0~200,200,9,22.5,13.5" & vbLf
    s = s & "200 x 200 x 10.0~200x200x10.0~200,200,10,25,15" & vbLf
    s = s & "200 x 200 x 12.5~200x200x12.5~200,200,12.5,31.25,18.75" & vbLf
    s = s & "250 x 250 x 6.0~250x250x6.0~250,250,6,15,9" & vbLf
    s = s & "250 x 250 x 9.0~250x250x9.0~250,250,9,22.5,13.5" & vbLf
    s = s & "250 x 250 x 10.0~250x250x10.0~250,250,10,25,15" & vbLf
    s = s & "250 x 250 x 12.5~250x250x12.5~250,250,12.5,31.25,18.75" & vbLf
    s = s & "250 x 250 x 16.0~250x250x16.0~250,250,16,40,24" & vbLf
    Cat1 = s
End Function

Private Function Cat2() As String
    Dim s As String
    s = s & "#AU_RHS|Australia (AS/NZS)|RHS - rectangular hollow section|RHS|AS/NZS 1163|C350L0|RHS|mm|RHS" & vbLf
    s = s & "50 x 20 x 1.6~50x20x1.6~20,50,1.6,3.2,1.6" & vbLf
    s = s & "50 x 20 x 2.0~50x20x2.0~20,50,2,4,2" & vbLf
    s = s & "50 x 20 x 2.5~50x20x2.5~20,50,2.5,5,2.5" & vbLf
    s = s & "50 x 20 x 3.0~50x20x3.0~20,50,3,6,3" & vbLf
    s = s & "50 x 25 x 1.6~50x25x1.6~25,50,1.6,3.2,1.6" & vbLf
    s = s & "50 x 25 x 2.0~50x25x2.0~25,50,2,4,2" & vbLf
    s = s & "50 x 25 x 2.5~50x25x2.5~25,50,2.5,5,2.5" & vbLf
    s = s & "50 x 25 x 3.0~50x25x3.0~25,50,3,6,3" & vbLf
    s = s & "65 x 35 x 2.0~65x35x2.0~35,65,2,4,2" & vbLf
    s = s & "65 x 35 x 2.5~65x35x2.5~35,65,2.5,5,2.5" & vbLf
    s = s & "65 x 35 x 3.0~65x35x3.0~35,65,3,6,3" & vbLf
    s = s & "65 x 35 x 4.0~65x35x4.0~35,65,4,10,6" & vbLf
    s = s & "75 x 25 x 1.6~75x25x1.6~25,75,1.6,3.2,1.6" & vbLf
    s = s & "75 x 25 x 2.0~75x25x2.0~25,75,2,4,2" & vbLf
    s = s & "75 x 25 x 2.5~75x25x2.5~25,75,2.5,5,2.5" & vbLf
    s = s & "75 x 50 x 1.6~75x50x1.6~50,75,1.6,3.2,1.6" & vbLf
    s = s & "75 x 50 x 2.0~75x50x2.0~50,75,2,4,2" & vbLf
    s = s & "75 x 50 x 2.5~75x50x2.5~50,75,2.5,5,2.5" & vbLf
    s = s & "75 x 50 x 3.0~75x50x3.0~50,75,3,6,3" & vbLf
    s = s & "75 x 50 x 4.0~75x50x4.0~50,75,4,10,6" & vbLf
    s = s & "75 x 50 x 5.0~75x50x5.0~50,75,5,12.5,7.5" & vbLf
    s = s & "75 x 50 x 6.0~75x50x6.0~50,75,6,15,9" & vbLf
    s = s & "100 x 50 x 1.6~100x50x1.6~50,100,1.6,3.2,1.6" & vbLf
    s = s & "100 x 50 x 2.0~100x50x2.0~50,100,2,4,2" & vbLf
    s = s & "100 x 50 x 2.5~100x50x2.5~50,100,2.5,5,2.5" & vbLf
    s = s & "100 x 50 x 3.0~100x50x3.0~50,100,3,6,3" & vbLf
    s = s & "100 x 50 x 3.5~100x50x3.5~50,100,3.5,8.75,5.25" & vbLf
    s = s & "100 x 50 x 4.0~100x50x4.0~50,100,4,10,6" & vbLf
    s = s & "100 x 50 x 5.0~100x50x5.0~50,100,5,12.5,7.5" & vbLf
    s = s & "100 x 50 x 6.0~100x50x6.0~50,100,6,15,9" & vbLf
    s = s & "125 x 75 x 2.5~125x75x2.5~75,125,2.5,5,2.5" & vbLf
    s = s & "125 x 75 x 3.0~125x75x3.0~75,125,3,6,3" & vbLf
    s = s & "125 x 75 x 4.0~125x75x4.0~75,125,4,10,6" & vbLf
    s = s & "125 x 75 x 5.0~125x75x5.0~75,125,5,12.5,7.5" & vbLf
    s = s & "125 x 75 x 6.0~125x75x6.0~75,125,6,15,9" & vbLf
    s = s & "150 x 50 x 3.0~150x50x3.0~50,150,3,6,3" & vbLf
    s = s & "150 x 50 x 4.0~150x50x4.0~50,150,4,10,6" & vbLf
    s = s & "150 x 50 x 5.0~150x50x5.0~50,150,5,12.5,7.5" & vbLf
    s = s & "150 x 100 x 4.0~150x100x4.0~100,150,4,10,6" & vbLf
    s = s & "150 x 100 x 5.0~150x100x5.0~100,150,5,12.5,7.5" & vbLf
    s = s & "150 x 100 x 6.0~150x100x6.0~100,150,6,15,9" & vbLf
    s = s & "150 x 100 x 9.0~150x100x9.0~100,150,9,22.5,13.5" & vbLf
    s = s & "150 x 100 x 10.0~150x100x10.0~100,150,10,25,15" & vbLf
    s = s & "200 x 100 x 4.0~200x100x4.0~100,200,4,10,6" & vbLf
    s = s & "200 x 100 x 5.0~200x100x5.0~100,200,5,12.5,7.5" & vbLf
    s = s & "200 x 100 x 6.0~200x100x6.0~100,200,6,15,9" & vbLf
    s = s & "200 x 100 x 9.0~200x100x9.0~100,200,9,22.5,13.5" & vbLf
    s = s & "200 x 100 x 10.0~200x100x10.0~100,200,10,25,15" & vbLf
    s = s & "250 x 150 x 5.0~250x150x5.0~150,250,5,12.5,7.5" & vbLf
    s = s & "250 x 150 x 6.0~250x150x6.0~150,250,6,15,9" & vbLf
    s = s & "250 x 150 x 9.0~250x150x9.0~150,250,9,22.5,13.5" & vbLf
    s = s & "250 x 150 x 10.0~250x150x10.0~150,250,10,25,15" & vbLf
    s = s & "250 x 150 x 12.5~250x150x12.5~150,250,12.5,31.25,18.75" & vbLf
    Cat2 = s
End Function

Private Function Cat3() As String
    Dim s As String
    s = s & "#AU_PIPEM|Australia (AS/NZS)|Pipe, medium|Pipe medium|AS 1074|AS 1074|CHS|mm|Pipe medium" & vbLf
    s = s & "DN15  21.3 x 2.6~DN15_21.3x2.6~21.3,2.6" & vbLf
    s = s & "DN20  26.9 x 2.6~DN20_26.9x2.6~26.9,2.6" & vbLf
    s = s & "DN25  33.7 x 3.2~DN25_33.7x3.2~33.7,3.2" & vbLf
    s = s & "DN32  42.4 x 3.2~DN32_42.4x3.2~42.4,3.2" & vbLf
    s = s & "DN40  48.3 x 3.2~DN40_48.3x3.2~48.3,3.2" & vbLf
    s = s & "DN50  60.3 x 3.6~DN50_60.3x3.6~60.3,3.6" & vbLf
    s = s & "DN65  76.1 x 3.6~DN65_76.1x3.6~76.1,3.6" & vbLf
    s = s & "DN80  88.9 x 4.0~DN80_88.9x4.0~88.9,4" & vbLf
    s = s & "DN100  114.3 x 4.5~DN100_114.3x4.5~114.3,4.5" & vbLf
    s = s & "DN125  139.7 x 5.0~DN125_139.7x5.0~139.7,5" & vbLf
    s = s & "DN150  165.1 x 5.0~DN150_165.1x5.0~165.1,5" & vbLf
    Cat3 = s
End Function

Private Function Cat4() As String
    Dim s As String
    s = s & "#AU_PIPEH|Australia (AS/NZS)|Pipe, heavy|Pipe heavy|AS 1074|AS 1074|CHS|mm|Pipe heavy" & vbLf
    s = s & "DN15  21.3 x 3.2~DN15_21.3x3.2~21.3,3.2" & vbLf
    s = s & "DN20  26.9 x 3.2~DN20_26.9x3.2~26.9,3.2" & vbLf
    s = s & "DN25  33.7 x 4.0~DN25_33.7x4.0~33.7,4" & vbLf
    s = s & "DN32  42.4 x 4.0~DN32_42.4x4.0~42.4,4" & vbLf
    s = s & "DN40  48.3 x 4.0~DN40_48.3x4.0~48.3,4" & vbLf
    s = s & "DN50  60.3 x 4.5~DN50_60.3x4.5~60.3,4.5" & vbLf
    s = s & "DN65  76.1 x 4.5~DN65_76.1x4.5~76.1,4.5" & vbLf
    s = s & "DN80  88.9 x 5.0~DN80_88.9x5.0~88.9,5" & vbLf
    s = s & "DN100  114.3 x 5.4~DN100_114.3x5.4~114.3,5.4" & vbLf
    s = s & "DN125  139.7 x 5.4~DN125_139.7x5.4~139.7,5.4" & vbLf
    s = s & "DN150  165.1 x 5.4~DN150_165.1x5.4~165.1,5.4" & vbLf
    Cat4 = s
End Function

Private Function Cat5() As String
    Dim s As String
    s = s & "#AU_UB|Australia (AS/NZS)|UB - universal beam|UB|AS/NZS 3679.1|300|I|mm|" & vbLf
    s = s & "150UB14.0~150UB14.0~150,75,7,5,8" & vbLf
    s = s & "150UB18.0~150UB18.0~155,75,9.5,6,8" & vbLf
    s = s & "180UB16.1~180UB16.1~173,90,7,4.5,8.9" & vbLf
    s = s & "180UB18.1~180UB18.1~175,90,8,5,8.9" & vbLf
    s = s & "180UB22.2~180UB22.2~179,90,10,6,8.9" & vbLf
    s = s & "200UB18.2~200UB18.2~198,99,7,4.5,11" & vbLf
    s = s & "200UB22.3~200UB22.3~202,133,7,5,8.9" & vbLf
    s = s & "200UB25.4~200UB25.4~203,133,7.8,5.8,8.9" & vbLf
    s = s & "200UB29.8~200UB29.8~207,134,9.6,6.3,8.9" & vbLf
    s = s & "250UB25.7~250UB25.7~248,124,8,5,12" & vbLf
    s = s & "250UB31.4~250UB31.4~252,146,8.6,6.1,8.9" & vbLf
    s = s & "250UB37.3~250UB37.3~256,146,10.9,6.4,8.9" & vbLf
    s = s & "310UB32.0~310UB32.0~298,149,8,5.5,13" & vbLf
    s = s & "310UB40.4~310UB40.4~304,165,10.2,6.1,11.4" & vbLf
    s = s & "310UB46.2~310UB46.2~307,166,11.8,6.7,11.4" & vbLf
    s = s & "360UB44.7~360UB44.7~352,171,9.7,6.9,11.4" & vbLf
    s = s & "360UB50.7~360UB50.7~356,171,11.5,7.3,11.4" & vbLf
    s = s & "360UB56.7~360UB56.7~359,172,13,8,11.4" & vbLf
    s = s & "410UB53.7~410UB53.7~403,178,10.9,7.6,11.4" & vbLf
    s = s & "410UB59.7~410UB59.7~406,178,12.8,7.8,11.4" & vbLf
    s = s & "460UB67.1~460UB67.1~454,190,12.7,8.5,11.4" & vbLf
    s = s & "460UB74.6~460UB74.6~457,190,14.5,9.1,11.4" & vbLf
    s = s & "460UB82.1~460UB82.1~460,191,16,9.9,11.4" & vbLf
    s = s & "530UB82.0~530UB82.0~528,209,13.2,9.6,14" & vbLf
    s = s & "530UB92.4~530UB92.4~533,209,15.6,10.2,14" & vbLf
    s = s & "610UB101~610UB101~602,228,14.8,10.6,14" & vbLf
    s = s & "610UB113~610UB113~607,228,17.3,11.2,14" & vbLf
    s = s & "610UB125~610UB125~612,229,19.6,11.9,14" & vbLf
    Cat5 = s
End Function

Private Function Cat6() As String
    Dim s As String
    s = s & "#AU_UC|Australia (AS/NZS)|UC - universal column|UC|AS/NZS 3679.1|300|I|mm|" & vbLf
    s = s & "100UC14.8~100UC14.8~97,99,7,5,10" & vbLf
    s = s & "150UC23.4~150UC23.4~152,152,6.8,6.1,8.9" & vbLf
    s = s & "150UC30.0~150UC30.0~158,153,9.4,6.6,8.9" & vbLf
    s = s & "150UC37.2~150UC37.2~162,154,11.5,8.1,8.9" & vbLf
    s = s & "200UC46.2~200UC46.2~203,203,11,7.3,11.4" & vbLf
    s = s & "200UC52.2~200UC52.2~206,204,12.5,8,11.4" & vbLf
    s = s & "200UC59.5~200UC59.5~210,205,14.2,9.3,11.4" & vbLf
    s = s & "250UC72.9~250UC72.9~254,254,14.2,8.6,12.7" & vbLf
    s = s & "250UC89.5~250UC89.5~260,256,17.3,10.5,12.7" & vbLf
    s = s & "310UC96.8~310UC96.8~308,305,15.4,9.9,16.5" & vbLf
    s = s & "310UC118~310UC118~315,307,18.7,11.9,16.5" & vbLf
    s = s & "310UC137~310UC137~321,309,21.7,13.8,16.5" & vbLf
    s = s & "310UC158~310UC158~327,311,25,15.7,16.5" & vbLf
    Cat6 = s
End Function

Private Function Cat7() As String
    Dim s As String
    s = s & "#AU_DUCTC|Australia (AS/NZS)|Duct, round (spiral)|Duct round|AS 4254.2|Galvanised steel|DUCTC|mm|Duct round" & vbLf
    s = s & "100~100~100,0.5" & vbLf
    s = s & "125~125~125,0.5" & vbLf
    s = s & "150~150~150,0.5" & vbLf
    s = s & "160~160~160,0.5" & vbLf
    s = s & "200~200~200,0.5" & vbLf
    s = s & "250~250~250,0.6" & vbLf
    s = s & "300~300~300,0.6" & vbLf
    s = s & "315~315~315,0.6" & vbLf
    s = s & "355~355~355,0.6" & vbLf
    s = s & "400~400~400,0.6" & vbLf
    s = s & "450~450~450,0.6" & vbLf
    s = s & "500~500~500,0.8" & vbLf
    s = s & "560~560~560,0.8" & vbLf
    s = s & "630~630~630,0.8" & vbLf
    s = s & "710~710~710,0.8" & vbLf
    s = s & "800~800~800,1" & vbLf
    s = s & "900~900~900,1" & vbLf
    s = s & "1000~1000~1000,1" & vbLf
    Cat7 = s
End Function

Private Function Cat8() As String
    Dim s As String
    s = s & "#AU_DUCTR|Australia (AS/NZS)|Duct, rectangular|Duct rectangular|AS 4254.2|Galvanised steel|DUCTR|mm|Duct rectangular" & vbLf
    s = s & "200 x 100~200x100~200,100,0.6,0.6" & vbLf
    s = s & "200 x 150~200x150~200,150,0.6,0.6" & vbLf
    s = s & "250 x 150~250x150~250,150,0.6,0.6" & vbLf
    s = s & "300 x 150~300x150~300,150,0.6,0.6" & vbLf
    s = s & "300 x 200~300x200~300,200,0.6,0.6" & vbLf
    s = s & "400 x 200~400x200~400,200,0.6,0.6" & vbLf
    s = s & "400 x 300~400x300~400,300,0.6,0.6" & vbLf
    s = s & "500 x 250~500x250~500,250,0.6,0.6" & vbLf
    s = s & "500 x 300~500x300~500,300,0.6,0.6" & vbLf
    s = s & "600 x 300~600x300~600,300,0.6,0.6" & vbLf
    s = s & "600 x 400~600x400~600,400,0.6,0.6" & vbLf
    s = s & "800 x 400~800x400~800,400,0.8,0.8" & vbLf
    s = s & "800 x 500~800x500~800,500,0.8,0.8" & vbLf
    s = s & "1000 x 500~1000x500~1000,500,0.8,0.8" & vbLf
    s = s & "1200 x 600~1200x600~1200,600,1,1" & vbLf
    Cat8 = s
End Function

Private Function Cat9() As String
    Dim s As String
    s = s & "#AU_DUCTO|Australia (AS/NZS)|Duct, flat oval|Duct flat oval|AS 4254.2|Galvanised steel|DUCTO|mm|Duct flat oval" & vbLf
    s = s & "200 x 100~200x100~200,100,0.6" & vbLf
    s = s & "300 x 100~300x100~300,100,0.6" & vbLf
    s = s & "300 x 150~300x150~300,150,0.6" & vbLf
    s = s & "400 x 150~400x150~400,150,0.6" & vbLf
    s = s & "400 x 200~400x200~400,200,0.6" & vbLf
    s = s & "500 x 200~500x200~500,200,0.6" & vbLf
    s = s & "500 x 250~500x250~500,250,0.6" & vbLf
    s = s & "600 x 250~600x250~600,250,0.6" & vbLf
    s = s & "600 x 300~600x300~600,300,0.6" & vbLf
    s = s & "800 x 300~800x300~800,300,0.8" & vbLf
    s = s & "800 x 400~800x400~800,400,0.8" & vbLf
    s = s & "1000 x 400~1000x400~1000,400,0.8" & vbLf
    Cat9 = s
End Function

Private Function Cat10() As String
    Dim s As String
    s = s & "#AU_TFB|Australia (AS/NZS)|TFB - tapered flange beam|TFB|AS/NZS 3679.1|300|IT|mm|TFB" & vbLf
    s = s & "100TFB~100TFB~100,45,6,4.1,6,3,14" & vbLf
    s = s & "125TFB~125TFB~125,65,8.5,5,8,4,14" & vbLf
    Cat10 = s
End Function

Private Function Cat11() As String
    Dim s As String
    s = s & "#AU_BT|Australia (AS/NZS)|BT - tee cut from UB|BT|AS/NZS 3679.1|300|T|mm|BT" & vbLf
    s = s & "75BT7.0 (from 150UB14.0)~75BT7.0~75,75,7,5,8" & vbLf
    s = s & "75BT9.0 (from 150UB18.0)~75BT9.0~77.5,75,9.5,6,8" & vbLf
    s = s & "90BT8.1 (from 180UB16.1)~90BT8.1~86.5,90,7,4.5,8.9" & vbLf
    s = s & "90BT9.1 (from 180UB18.1)~90BT9.1~87.5,90,8,5,8.9" & vbLf
    s = s & "90BT11.1 (from 180UB22.2)~90BT11.1~89.5,90,10,6,8.9" & vbLf
    s = s & "100BT9.1 (from 200UB18.2)~100BT9.1~99,99,7,4.5,11" & vbLf
    s = s & "100BT11.2 (from 200UB22.3)~100BT11.2~101,133,7,5,8.9" & vbLf
    s = s & "100BT12.7 (from 200UB25.4)~100BT12.7~101.5,133,7.8,5.8,8.9" & vbLf
    s = s & "100BT14.9 (from 200UB29.8)~100BT14.9~103.5,134,9.6,6.3,8.9" & vbLf
    s = s & "125BT12.8 (from 250UB25.7)~125BT12.8~124,124,8,5,12" & vbLf
    s = s & "125BT15.7 (from 250UB31.4)~125BT15.7~126,146,8.6,6.1,8.9" & vbLf
    s = s & "125BT18.6 (from 250UB37.3)~125BT18.6~128,146,10.9,6.4,8.9" & vbLf
    s = s & "155BT16.0 (from 310UB32.0)~155BT16.0~149,149,8,5.5,13" & vbLf
    s = s & "155BT20.2 (from 310UB40.4)~155BT20.2~152,165,10.2,6.1,11.4" & vbLf
    s = s & "155BT23.1 (from 310UB46.2)~155BT23.1~153.5,166,11.8,6.7,11.4" & vbLf
    s = s & "180BT22.4 (from 360UB44.7)~180BT22.4~176,171,9.7,6.9,11.4" & vbLf
    s = s & "180BT25.4 (from 360UB50.7)~180BT25.4~178,171,11.5,7.3,11.4" & vbLf
    s = s & "180BT28.4 (from 360UB56.7)~180BT28.4~179.5,172,13,8,11.4" & vbLf
    s = s & "205BT26.9 (from 410UB53.7)~205BT26.9~201.5,178,10.9,7.6,11.4" & vbLf
    s = s & "205BT29.9 (from 410UB59.7)~205BT29.9~203,178,12.8,7.8,11.4" & vbLf
    s = s & "230BT33.5 (from 460UB67.1)~230BT33.5~227,190,12.7,8.5,11.4" & vbLf
    s = s & "230BT37.3 (from 460UB74.6)~230BT37.3~228.5,190,14.5,9.1,11.4" & vbLf
    s = s & "230BT41.0 (from 460UB82.1)~230BT41.0~230,191,16,9.9,11.4" & vbLf
    s = s & "265BT41.0 (from 530UB82.0)~265BT41.0~264,209,13.2,9.6,14" & vbLf
    s = s & "265BT46.2 (from 530UB92.4)~265BT46.2~266.5,209,15.6,10.2,14" & vbLf
    s = s & "305BT50.5 (from 610UB101)~305BT50.5~301,228,14.8,10.6,14" & vbLf
    s = s & "305BT56.5 (from 610UB113)~305BT56.5~303.5,228,17.3,11.2,14" & vbLf
    s = s & "305BT62.5 (from 610UB125)~305BT62.5~306,229,19.6,11.9,14" & vbLf
    Cat11 = s
End Function

Private Function Cat12() As String
    Dim s As String
    s = s & "#AU_CT|Australia (AS/NZS)|CT - tee cut from UC|CT|AS/NZS 3679.1|300|T|mm|CT" & vbLf
    s = s & "50CT7.4 (from 100UC14.8)~50CT7.4~48.5,99,7,5,10" & vbLf
    s = s & "75CT11.7 (from 150UC23.4)~75CT11.7~76,152,6.8,6.1,8.9" & vbLf
    s = s & "75CT15.0 (from 150UC30.0)~75CT15.0~79,153,9.4,6.6,8.9" & vbLf
    s = s & "75CT18.6 (from 150UC37.2)~75CT18.6~81,154,11.5,8.1,8.9" & vbLf
    s = s & "100CT23.1 (from 200UC46.2)~100CT23.1~101.5,203,11,7.3,11.4" & vbLf
    s = s & "100CT26.1 (from 200UC52.2)~100CT26.1~103,204,12.5,8,11.4" & vbLf
    s = s & "100CT29.8 (from 200UC59.5)~100CT29.8~105,205,14.2,9.3,11.4" & vbLf
    s = s & "125CT36.5 (from 250UC72.9)~125CT36.5~127,254,14.2,8.6,12.7" & vbLf
    s = s & "125CT44.8 (from 250UC89.5)~125CT44.8~130,256,17.3,10.5,12.7" & vbLf
    s = s & "155CT48.4 (from 310UC96.8)~155CT48.4~154,305,15.4,9.9,16.5" & vbLf
    s = s & "155CT59.0 (from 310UC118)~155CT59.0~157.5,307,18.7,11.9,16.5" & vbLf
    s = s & "155CT68.5 (from 310UC137)~155CT68.5~160.5,309,21.7,13.8,16.5" & vbLf
    s = s & "155CT79.0 (from 310UC158)~155CT79.0~163.5,311,25,15.7,16.5" & vbLf
    Cat12 = s
End Function

Private Function Cat13() As String
    Dim s As String
    s = s & "#AU_PFC|Australia (AS/NZS)|PFC - parallel flange channel|PFC|AS/NZS 3679.1|300|C|mm|" & vbLf
    s = s & "75PFC~75PFC~75,40,6.1,3.8,8,0,0" & vbLf
    s = s & "100PFC~100PFC~100,50,6.7,4.2,8,0,0" & vbLf
    s = s & "125PFC~125PFC~125,65,7.5,4.7,8,0,0" & vbLf
    s = s & "150PFC~150PFC~150,75,9.5,6,10,0,0" & vbLf
    s = s & "180PFC~180PFC~180,75,11,6,12,0,0" & vbLf
    s = s & "200PFC~200PFC~200,75,12,6,12,0,0" & vbLf
    s = s & "230PFC~230PFC~230,75,12,6.5,12,0,0" & vbLf
    s = s & "250PFC~250PFC~250,90,15,8,12,0,0" & vbLf
    s = s & "300PFC~300PFC~300,90,16,8,14,0,0" & vbLf
    s = s & "380PFC~380PFC~380,100,17.5,10,14,0,0" & vbLf
    Cat13 = s
End Function

Private Function Cat14() As String
    Dim s As String
    s = s & "#AU_EA|Australia (AS/NZS)|EA - equal angle|EA|AS/NZS 3679.1|300|L|mm|EA" & vbLf
    s = s & "25 x 25 x 3~25x25x3~25,25,3,3.5,1.75" & vbLf
    s = s & "25 x 25 x 5~25x25x5~25,25,5,3.5,1.75" & vbLf
    s = s & "30 x 30 x 3~30x30x3~30,30,3,5,2.4" & vbLf
    s = s & "30 x 30 x 5~30x30x5~30,30,5,5,2.5" & vbLf
    s = s & "40 x 40 x 3~40x40x3~40,40,3,6,2.4" & vbLf
    s = s & "40 x 40 x 5~40x40x5~40,40,5,6,3" & vbLf
    s = s & "50 x 50 x 3~50x50x3~50,50,3,7,2.4" & vbLf
    s = s & "50 x 50 x 5~50x50x5~50,50,5,7,3.5" & vbLf
    s = s & "50 x 50 x 6~50x50x6~50,50,6,7,3.5" & vbLf
    s = s & "50 x 50 x 8~50x50x8~50,50,8,7,3.5" & vbLf
    s = s & "55 x 55 x 5~55x55x5~55,55,5,8,4" & vbLf
    s = s & "55 x 55 x 6~55x55x6~55,55,6,8,4" & vbLf
    s = s & "65 x 65 x 5~65x65x5~65,65,5,9,4" & vbLf
    s = s & "65 x 65 x 6~65x65x6~65,65,6,9,4.5" & vbLf
    s = s & "65 x 65 x 8~65x65x8~65,65,8,9,4.5" & vbLf
    s = s & "65 x 65 x 10~65x65x10~65,65,10,9,4.5" & vbLf
    s = s & "75 x 75 x 5~75x75x5~75,75,5,9,4" & vbLf
    s = s & "75 x 75 x 6~75x75x6~75,75,6,9,4.5" & vbLf
    s = s & "75 x 75 x 8~75x75x8~75,75,8,9,4.5" & vbLf
    s = s & "75 x 75 x 10~75x75x10~75,75,10,9,4.5" & vbLf
    s = s & "90 x 90 x 6~90x90x6~90,90,6,11,4.8" & vbLf
    s = s & "90 x 90 x 8~90x90x8~90,90,8,11,5.5" & vbLf
    s = s & "90 x 90 x 10~90x90x10~90,90,10,11,5.5" & vbLf
    s = s & "100 x 100 x 6~100x100x6~100,100,6,12,4.8" & vbLf
    s = s & "100 x 100 x 8~100x100x8~100,100,8,12,6" & vbLf
    s = s & "100 x 100 x 10~100x100x10~100,100,10,12,6" & vbLf
    s = s & "100 x 100 x 12~100x100x12~100,100,12,12,6" & vbLf
    s = s & "125 x 125 x 8~125x125x8~125,125,8,13,6.4" & vbLf
    s = s & "125 x 125 x 10~125x125x10~125,125,10,13,6.5" & vbLf
    s = s & "125 x 125 x 12~125x125x12~125,125,12,13,6.5" & vbLf
    s = s & "125 x 125 x 16~125x125x16~125,125,16,13,6.5" & vbLf
    s = s & "150 x 150 x 10~150x150x10~150,150,10,16,8" & vbLf
    s = s & "150 x 150 x 12~150x150x12~150,150,12,16,8" & vbLf
    s = s & "150 x 150 x 16~150x150x16~150,150,16,16,8" & vbLf
    s = s & "150 x 150 x 19~150x150x19~150,150,19,16,8" & vbLf
    s = s & "200 x 200 x 13~200x200x13~200,200,13,18,9" & vbLf
    s = s & "200 x 200 x 16~200x200x16~200,200,16,18,9" & vbLf
    s = s & "200 x 200 x 18~200x200x18~200,200,18,18,9" & vbLf
    s = s & "200 x 200 x 20~200x200x20~200,200,20,18,9" & vbLf
    s = s & "200 x 200 x 26~200x200x26~200,200,26,18,9" & vbLf
    Cat14 = s
End Function

Private Function Cat15() As String
    Dim s As String
    s = s & "#AU_UA|Australia (AS/NZS)|UA - unequal angle|UA|AS/NZS 3679.1|300|L|mm|UA" & vbLf
    s = s & "75 x 50 x 5~75x50x5~75,50,5,9,4" & vbLf
    s = s & "75 x 50 x 6~75x50x6~75,50,6,9,4.5" & vbLf
    s = s & "75 x 50 x 8~75x50x8~75,50,8,9,4.5" & vbLf
    s = s & "100 x 75 x 6~100x75x6~100,75,6,12,4.8" & vbLf
    s = s & "100 x 75 x 8~100x75x8~100,75,8,12,6" & vbLf
    s = s & "100 x 75 x 10~100x75x10~100,75,10,12,6" & vbLf
    s = s & "125 x 75 x 6~125x75x6~125,75,6,13,4.8" & vbLf
    s = s & "125 x 75 x 8~125x75x8~125,75,8,13,6.4" & vbLf
    s = s & "125 x 75 x 10~125x75x10~125,75,10,13,6.5" & vbLf
    s = s & "125 x 75 x 12~125x75x12~125,75,12,13,6.5" & vbLf
    s = s & "150 x 90 x 8~150x90x8~150,90,8,16,6.4" & vbLf
    s = s & "150 x 90 x 10~150x90x10~150,90,10,16,8" & vbLf
    s = s & "150 x 90 x 12~150x90x12~150,90,12,16,8" & vbLf
    s = s & "150 x 90 x 16~150x90x16~150,90,16,16,8" & vbLf
    s = s & "150 x 100 x 10~150x100x10~150,100,10,16,8" & vbLf
    s = s & "150 x 100 x 12~150x100x12~150,100,12,16,8" & vbLf
    Cat15 = s
End Function

Private Function Cat16() As String
    Dim s As String
    s = s & "#AU_CFA|Australia (AS/NZS)|Cold-formed equal angle (DuraGal)|CF angle|AS/NZS 4600|C450L0|LCF|mm|CF angle" & vbLf
    s = s & "30 x 30 x 2.0~30x30x2.0~30,30,2,2" & vbLf
    s = s & "30 x 30 x 2.5~30x30x2.5~30,30,2.5,2.5" & vbLf
    s = s & "40 x 40 x 2.5~40x40x2.5~40,40,2.5,2.5" & vbLf
    s = s & "40 x 40 x 4.0~40x40x4.0~40,40,4,4" & vbLf
    s = s & "50 x 50 x 2.5~50x50x2.5~50,50,2.5,2.5" & vbLf
    s = s & "50 x 50 x 3.0~50x50x3.0~50,50,3,3" & vbLf
    s = s & "50 x 50 x 4.0~50x50x4.0~50,50,4,4" & vbLf
    s = s & "50 x 50 x 5.0~50x50x5.0~50,50,5,5" & vbLf
    s = s & "65 x 65 x 4.0~65x65x4.0~65,65,4,4" & vbLf
    s = s & "65 x 65 x 5.0~65x65x5.0~65,65,5,5" & vbLf
    s = s & "75 x 75 x 4.0~75x75x4.0~75,75,4,4" & vbLf
    s = s & "75 x 75 x 5.0~75x75x5.0~75,75,5,5" & vbLf
    s = s & "75 x 75 x 6.0~75x75x6.0~75,75,6,6" & vbLf
    s = s & "90 x 90 x 5.0~90x90x5.0~90,90,5,5" & vbLf
    s = s & "100 x 100 x 6.0~100x100x6.0~100,100,6,6" & vbLf
    Cat16 = s
End Function

Private Function Cat17() As String
    Dim s As String
    s = s & "#AU_CFC|Australia (AS/NZS)|Cold-formed channel (DuraGal CC)|CF channel|AS/NZS 4600|C450L0|CCF|mm|CF channel" & vbLf
    s = s & "75 x 40 x 4.0 CC~75x40x4.0CC~75,40,4,4" & vbLf
    s = s & "100 x 50 x 4.0 CC~100x50x4.0CC~100,50,4,4" & vbLf
    s = s & "125 x 65 x 4.0 CC~125x65x4.0CC~125,65,4,4" & vbLf
    s = s & "150 x 75 x 5.0 CC~150x75x5.0CC~150,75,5,5" & vbLf
    s = s & "200 x 75 x 5.0 CC~200x75x5.0CC~200,75,5,5" & vbLf
    s = s & "250 x 90 x 6.0 CC~250x90x6.0CC~250,90,6,6" & vbLf
    s = s & "300 x 90 x 6.0 CC~300x90x6.0CC~300,90,6,6" & vbLf
    Cat17 = s
End Function

Private Function Cat18() As String
    Dim s As String
    s = s & "#AU_CEE|Australia (AS/NZS)|C purlin / girt (Cee)|C purlin|AS/NZS 4600 (Lysaght)|G450 Z350|LC|mm|C purlin" & vbLf
    s = s & "C10010~C10010~102,51,12.5,1,5" & vbLf
    s = s & "C10012~C10012~102,51,12.5,1.2,5" & vbLf
    s = s & "C10015~C10015~102,51,13.5,1.5,5" & vbLf
    s = s & "C10019~C10019~102,51,14.5,1.9,5" & vbLf
    s = s & "C15012~C15012~152,64,14.5,1.2,5" & vbLf
    s = s & "C15015~C15015~152,64,15.5,1.5,5" & vbLf
    s = s & "C15019~C15019~152,64,16.5,1.9,5" & vbLf
    s = s & "C15024~C15024~152,64,18.5,2.4,5" & vbLf
    s = s & "C20015~C20015~203,76,15.5,1.5,5" & vbLf
    s = s & "C20019~C20019~203,76,19,1.9,5" & vbLf
    s = s & "C20024~C20024~203,76,21,2.4,5" & vbLf
    s = s & "C25019~C25019~254,76,18.5,1.9,5" & vbLf
    s = s & "C25024~C25024~254,76,20.5,2.4,5" & vbLf
    s = s & "C30024~C30024~300,96,27.5,2.4,5" & vbLf
    s = s & "C30030~C30030~300,96,31.5,3,5" & vbLf
    s = s & "C35030~C35030~350,125,30,3,5" & vbLf
    Cat18 = s
End Function

Private Function Cat19() As String
    Dim s As String
    s = s & "#AU_ZED|Australia (AS/NZS)|Z purlin / girt (Zed)|Z purlin|AS/NZS 4600 (Lysaght)|G450 Z350|LZ|mm|Z purlin" & vbLf
    s = s & "Z10010~Z10010~102,53,49,12.5,1,5" & vbLf
    s = s & "Z10012~Z10012~102,53,49,12.5,1.2,5" & vbLf
    s = s & "Z10015~Z10015~102,53,49,13.5,1.5,5" & vbLf
    s = s & "Z10019~Z10019~102,53,49,14.5,1.9,5" & vbLf
    s = s & "Z15012~Z15012~152,65,61,14.5,1.2,5" & vbLf
    s = s & "Z15015~Z15015~152,65,61,15.5,1.5,5" & vbLf
    s = s & "Z15019~Z15019~152,65,61,16.5,1.9,5" & vbLf
    s = s & "Z15024~Z15024~152,65,61,18.5,2.4,5" & vbLf
    s = s & "Z20015~Z20015~203,79,74,15.5,1.5,5" & vbLf
    s = s & "Z20019~Z20019~203,79,74,19,1.9,5" & vbLf
    s = s & "Z20024~Z20024~203,79,74,21,2.4,5" & vbLf
    s = s & "Z25019~Z25019~254,79,74,18.5,1.9,5" & vbLf
    s = s & "Z25024~Z25024~254,79,74,20.5,2.4,5" & vbLf
    s = s & "Z30024~Z30024~300,100,93,27.5,2.4,5" & vbLf
    s = s & "Z30030~Z30030~300,100,93,31.5,3,5" & vbLf
    s = s & "Z35030~Z35030~350,129,121,30,3,5" & vbLf
    Cat19 = s
End Function

Private Function Cat20() As String
    Dim s As String
    s = s & "#AU_STRUT|Australia (AS/NZS)|Strut channel|Strut|Unistrut type|Pre-galvanised|STRUT|mm|Strut" & vbLf
    s = s & "41 x 41 x 2.5 (P1000)~41x41x2.5~41.3,41.3,2.5,22,9,1" & vbLf
    s = s & "41 x 21 x 2.5 (P3300)~41x21x2.5~41.3,21,2.5,22,7,1" & vbLf
    s = s & "41 x 41 x 1.5~41x41x1.5~41.3,41.3,1.5,22,9,1" & vbLf
    s = s & "41 x 21 x 1.5~41x21x1.5~41.3,21,1.5,22,7,1" & vbLf
    Cat20 = s
End Function

Private Function Cat21() As String
    Dim s As String
    s = s & "#AU_STRUT2|Australia (AS/NZS)|Strut channel, back-to-back|Strut back-to-back|Unistrut type|Pre-galvanised|STRUT2|mm|Strut back-to-back" & vbLf
    s = s & "41 x 82 x 2.5 (P1001)~41x82x2.5~41.3,41.3,2.5,22,9,1" & vbLf
    s = s & "41 x 42 x 2.5 (P3301)~41x42x2.5~41.3,21,2.5,22,7,1" & vbLf
    Cat21 = s
End Function

Private Function Cat22() As String
    Dim s As String
    s = s & "#AU_FLAT|Australia (AS/NZS)|Flat bar|Flat bar|AS/NZS 3679.1|300|FLAT|mm|Flat bar" & vbLf
    s = s & "20 x 3~20x3~20,3" & vbLf
    s = s & "20 x 5~20x5~20,5" & vbLf
    s = s & "25 x 3~25x3~25,3" & vbLf
    s = s & "25 x 5~25x5~25,5" & vbLf
    s = s & "25 x 6~25x6~25,6" & vbLf
    s = s & "32 x 5~32x5~32,5" & vbLf
    s = s & "32 x 6~32x6~32,6" & vbLf
    s = s & "40 x 5~40x5~40,5" & vbLf
    s = s & "40 x 6~40x6~40,6" & vbLf
    s = s & "40 x 10~40x10~40,10" & vbLf
    s = s & "50 x 5~50x5~50,5" & vbLf
    s = s & "50 x 6~50x6~50,6" & vbLf
    s = s & "50 x 8~50x8~50,8" & vbLf
    s = s & "50 x 10~50x10~50,10" & vbLf
    s = s & "65 x 6~65x6~65,6" & vbLf
    s = s & "65 x 10~65x10~65,10" & vbLf
    s = s & "75 x 6~75x6~75,6" & vbLf
    s = s & "75 x 8~75x8~75,8" & vbLf
    s = s & "75 x 10~75x10~75,10" & vbLf
    s = s & "75 x 12~75x12~75,12" & vbLf
    s = s & "100 x 6~100x6~100,6" & vbLf
    s = s & "100 x 8~100x8~100,8" & vbLf
    s = s & "100 x 10~100x10~100,10" & vbLf
    s = s & "100 x 12~100x12~100,12" & vbLf
    s = s & "100 x 16~100x16~100,16" & vbLf
    s = s & "130 x 10~130x10~130,10" & vbLf
    s = s & "150 x 10~150x10~150,10" & vbLf
    s = s & "150 x 12~150x12~150,12" & vbLf
    s = s & "150 x 16~150x16~150,16" & vbLf
    s = s & "200 x 10~200x10~200,10" & vbLf
    s = s & "200 x 12~200x12~200,12" & vbLf
    s = s & "200 x 16~200x16~200,16" & vbLf
    s = s & "200 x 20~200x20~200,20" & vbLf
    Cat22 = s
End Function

Private Function Cat23() As String
    Dim s As String
    s = s & "#AU_RBAR|Australia (AS/NZS)|Round bar|Round bar|AS/NZS 3679.1|300|RBAR|mm|Round bar" & vbLf
    s = s & "10~10~10" & vbLf
    s = s & "12~12~12" & vbLf
    s = s & "16~16~16" & vbLf
    s = s & "20~20~20" & vbLf
    s = s & "25~25~25" & vbLf
    s = s & "30~30~30" & vbLf
    s = s & "32~32~32" & vbLf
    s = s & "40~40~40" & vbLf
    s = s & "50~50~50" & vbLf
    s = s & "60~60~60" & vbLf
    s = s & "75~75~75" & vbLf
    s = s & "100~100~100" & vbLf
    Cat23 = s
End Function

Private Function Cat24() As String
    Dim s As String
    s = s & "#AU_SBAR|Australia (AS/NZS)|Square bar|Square bar|AS/NZS 3679.1|300|SBAR|mm|Square bar" & vbLf
    s = s & "10~10~10" & vbLf
    s = s & "12~12~12" & vbLf
    s = s & "16~16~16" & vbLf
    s = s & "20~20~20" & vbLf
    s = s & "25~25~25" & vbLf
    s = s & "32~32~32" & vbLf
    s = s & "40~40~40" & vbLf
    s = s & "50~50~50" & vbLf
    Cat24 = s
End Function

Private Function Cat25() As String
    Dim s As String
    s = s & "#AU_MGP|Australia (AS/NZS)|Timber, seasoned pine MGP10|Timber MGP10|AS/NZS 1748|MGP10|TIMBER|mm|Timber MGP10" & vbLf
    s = s & "70 x 35~70x35~35,70,2" & vbLf
    s = s & "70 x 45~70x45~45,70,2" & vbLf
    s = s & "90 x 35~90x35~35,90,2" & vbLf
    s = s & "90 x 45~90x45~45,90,2" & vbLf
    s = s & "120 x 35~120x35~35,120,2" & vbLf
    s = s & "120 x 45~120x45~45,120,2" & vbLf
    s = s & "140 x 35~140x35~35,140,2" & vbLf
    s = s & "140 x 45~140x45~45,140,2" & vbLf
    s = s & "190 x 35~190x35~35,190,2" & vbLf
    s = s & "190 x 45~190x45~45,190,2" & vbLf
    s = s & "240 x 35~240x35~35,240,2" & vbLf
    s = s & "240 x 45~240x45~45,240,2" & vbLf
    s = s & "290 x 45~290x45~45,290,2" & vbLf
    Cat25 = s
End Function

Private Function Cat26() As String
    Dim s As String
    s = s & "#AU_F17|Australia (AS/NZS)|Timber, seasoned hardwood F17|Timber F17|AS 2082|F17|TIMBER|mm|Timber F17" & vbLf
    s = s & "70 x 35~70x35~35,70,0" & vbLf
    s = s & "70 x 45~70x45~45,70,0" & vbLf
    s = s & "90 x 35~90x35~35,90,0" & vbLf
    s = s & "90 x 45~90x45~45,90,0" & vbLf
    s = s & "120 x 35~120x35~35,120,0" & vbLf
    s = s & "140 x 35~140x35~35,140,0" & vbLf
    s = s & "140 x 45~140x45~45,140,0" & vbLf
    s = s & "190 x 35~190x35~35,190,0" & vbLf
    s = s & "190 x 45~190x45~45,190,0" & vbLf
    s = s & "240 x 45~240x45~45,240,0" & vbLf
    s = s & "290 x 45~290x45~45,290,0" & vbLf
    Cat26 = s
End Function

Private Function Cat27() As String
    Dim s As String
    s = s & "#AU_LVL|Australia (AS/NZS)|LVL beam|LVL|AS/NZS 4357|LVL13|TIMBER|mm|LVL" & vbLf
    s = s & "150 x 45~150x45~45,150,0" & vbLf
    s = s & "170 x 45~170x45~45,170,0" & vbLf
    s = s & "200 x 45~200x45~45,200,0" & vbLf
    s = s & "240 x 45~240x45~45,240,0" & vbLf
    s = s & "300 x 45~300x45~45,300,0" & vbLf
    s = s & "360 x 45~360x45~45,360,0" & vbLf
    s = s & "400 x 45~400x45~45,400,0" & vbLf
    s = s & "200 x 63~200x63~63,200,0" & vbLf
    s = s & "240 x 63~240x63~63,240,0" & vbLf
    s = s & "300 x 63~300x63~63,300,0" & vbLf
    s = s & "360 x 63~360x63~63,360,0" & vbLf
    s = s & "400 x 63~400x63~63,400,0" & vbLf
    Cat27 = s
End Function

Private Function Cat28() As String
    Dim s As String
    s = s & "#AU_GLULAM|Australia (AS/NZS)|Glulam beam|Glulam|AS/NZS 1328|GL18|TIMBER|mm|Glulam" & vbLf
    s = s & "180 x 65~180x65~65,180,0" & vbLf
    s = s & "240 x 65~240x65~65,240,0" & vbLf
    s = s & "300 x 65~300x65~65,300,0" & vbLf
    s = s & "270 x 85~270x85~85,270,0" & vbLf
    s = s & "315 x 85~315x85~85,315,0" & vbLf
    s = s & "360 x 85~360x85~85,360,0" & vbLf
    s = s & "405 x 85~405x85~85,405,0" & vbLf
    s = s & "450 x 135~450x135~135,450,0" & vbLf
    s = s & "540 x 135~540x135~135,540,0" & vbLf
    s = s & "630 x 135~630x135~135,630,0" & vbLf
    Cat28 = s
End Function

Private Function Cat29() As String
    Dim s As String
    s = s & "#AU_IJOIST|Australia (AS/NZS)|I-joist (LVL flanges)|I-joist|AS/NZS 4063|Typical|I|mm|I-joist" & vbLf
    s = s & "HJ200 45~HJ20045~200,45,36,10,0" & vbLf
    s = s & "HJ240 45~HJ24045~240,45,36,10,0" & vbLf
    s = s & "HJ240 63~HJ24063~240,63,36,10,0" & vbLf
    s = s & "HJ240 90~HJ24090~240,90,36,10,0" & vbLf
    s = s & "HJ300 45~HJ30045~300,45,36,10,0" & vbLf
    s = s & "HJ300 63~HJ30063~300,63,36,10,0" & vbLf
    s = s & "HJ300 90~HJ30090~300,90,36,10,0" & vbLf
    s = s & "HJ360 63~HJ36063~360,63,36,10,0" & vbLf
    s = s & "HJ360 90~HJ36090~360,90,36,10,0" & vbLf
    s = s & "HJ400 90~HJ40090~400,90,36,10,0" & vbLf
    Cat29 = s
End Function

Private Function Cat30() As String
    Dim s As String
    s = s & "#EU_CHS|Europe (EN)|CHS - circular hollow section|CHS|EN 10219|S355J2H|CHS|mm|CHS" & vbLf
    s = s & "21.3 x 2.0~21.3x2.0~21.3,2" & vbLf
    s = s & "21.3 x 2.6~21.3x2.6~21.3,2.6" & vbLf
    s = s & "21.3 x 3.2~21.3x3.2~21.3,3.2" & vbLf
    s = s & "26.9 x 2.0~26.9x2.0~26.9,2" & vbLf
    s = s & "26.9 x 2.6~26.9x2.6~26.9,2.6" & vbLf
    s = s & "26.9 x 3.2~26.9x3.2~26.9,3.2" & vbLf
    s = s & "33.7 x 2.0~33.7x2.0~33.7,2" & vbLf
    s = s & "33.7 x 2.6~33.7x2.6~33.7,2.6" & vbLf
    s = s & "33.7 x 3.2~33.7x3.2~33.7,3.2" & vbLf
    s = s & "33.7 x 4.0~33.7x4.0~33.7,4" & vbLf
    s = s & "42.4 x 2.0~42.4x2.0~42.4,2" & vbLf
    s = s & "42.4 x 2.6~42.4x2.6~42.4,2.6" & vbLf
    s = s & "42.4 x 3.2~42.4x3.2~42.4,3.2" & vbLf
    s = s & "42.4 x 4.0~42.4x4.0~42.4,4" & vbLf
    s = s & "48.3 x 2.0~48.3x2.0~48.3,2" & vbLf
    s = s & "48.3 x 2.6~48.3x2.6~48.3,2.6" & vbLf
    s = s & "48.3 x 3.2~48.3x3.2~48.3,3.2" & vbLf
    s = s & "48.3 x 4.0~48.3x4.0~48.3,4" & vbLf
    s = s & "48.3 x 5.0~48.3x5.0~48.3,5" & vbLf
    s = s & "60.3 x 2.0~60.3x2.0~60.3,2" & vbLf
    s = s & "60.3 x 2.6~60.3x2.6~60.3,2.6" & vbLf
    s = s & "60.3 x 3.2~60.3x3.2~60.3,3.2" & vbLf
    s = s & "60.3 x 4.0~60.3x4.0~60.3,4" & vbLf
    s = s & "60.3 x 5.0~60.3x5.0~60.3,5" & vbLf
    s = s & "76.1 x 2.0~76.1x2.0~76.1,2" & vbLf
    s = s & "76.1 x 3.0~76.1x3.0~76.1,3" & vbLf
    s = s & "76.1 x 3.2~76.1x3.2~76.1,3.2" & vbLf
    s = s & "76.1 x 4.0~76.1x4.0~76.1,4" & vbLf
    s = s & "76.1 x 5.0~76.1x5.0~76.1,5" & vbLf
    s = s & "88.9 x 3.0~88.9x3.0~88.9,3" & vbLf
    s = s & "88.9 x 3.2~88.9x3.2~88.9,3.2" & vbLf
    s = s & "88.9 x 4.0~88.9x4.0~88.9,4" & vbLf
    s = s & "88.9 x 5.0~88.9x5.0~88.9,5" & vbLf
    s = s & "88.9 x 6.3~88.9x6.3~88.9,6.3" & vbLf
    s = s & "114.3 x 3.0~114.3x3.0~114.3,3" & vbLf
    s = s & "114.3 x 3.6~114.3x3.6~114.3,3.6" & vbLf
    s = s & "114.3 x 4.0~114.3x4.0~114.3,4" & vbLf
    s = s & "114.3 x 5.0~114.3x5.0~114.3,5" & vbLf
    s = s & "114.3 x 6.3~114.3x6.3~114.3,6.3" & vbLf
    s = s & "139.7 x 4.0~139.7x4.0~139.7,4" & vbLf
    s = s & "139.7 x 5.0~139.7x5.0~139.7,5" & vbLf
    s = s & "139.7 x 6.3~139.7x6.3~139.7,6.3" & vbLf
    s = s & "139.7 x 8.0~139.7x8.0~139.7,8" & vbLf
    s = s & "168.3 x 4.0~168.3x4.0~168.3,4" & vbLf
    s = s & "168.3 x 5.0~168.3x5.0~168.3,5" & vbLf
    s = s & "168.3 x 6.3~168.3x6.3~168.3,6.3" & vbLf
    s = s & "168.3 x 8.0~168.3x8.0~168.3,8" & vbLf
    s = s & "168.3 x 10.0~168.3x10.0~168.3,10" & vbLf
    s = s & "219.1 x 5.0~219.1x5.0~219.1,5" & vbLf
    s = s & "219.1 x 6.3~219.1x6.3~219.1,6.3" & vbLf
    s = s & "219.1 x 8.0~219.1x8.0~219.1,8" & vbLf
    s = s & "219.1 x 10.0~219.1x10.0~219.1,10" & vbLf
    s = s & "273 x 6.3~273x6.3~273,6.3" & vbLf
    s = s & "273 x 8.0~273x8.0~273,8" & vbLf
    s = s & "273 x 10.0~273x10.0~273,10" & vbLf
    s = s & "323.9 x 6.3~323.9x6.3~323.9,6.3" & vbLf
    s = s & "323.9 x 8.0~323.9x8.0~323.9,8" & vbLf
    s = s & "323.9 x 10.0~323.9x10.0~323.9,10" & vbLf
    s = s & "323.9 x 12.5~323.9x12.5~323.9,12.5" & vbLf
    Cat30 = s
End Function

Private Function Cat31() As String
    Dim s As String
    s = s & "#EU_SHS|Europe (EN)|SHS - square hollow section|SHS|EN 10219|S355J2H|RHS|mm|SHS" & vbLf
    s = s & "20 x 20 x 2.0~20x20x2.0~20,20,2,4,2" & vbLf
    s = s & "25 x 25 x 2.0~25x25x2.0~25,25,2,4,2" & vbLf
    s = s & "25 x 25 x 2.5~25x25x2.5~25,25,2.5,5,2.5" & vbLf
    s = s & "30 x 30 x 2.0~30x30x2.0~30,30,2,4,2" & vbLf
    s = s & "30 x 30 x 2.5~30x30x2.5~30,30,2.5,5,2.5" & vbLf
    s = s & "30 x 30 x 3.0~30x30x3.0~30,30,3,6,3" & vbLf
    s = s & "40 x 40 x 2.0~40x40x2.0~40,40,2,4,2" & vbLf
    s = s & "40 x 40 x 3.0~40x40x3.0~40,40,3,6,3" & vbLf
    s = s & "40 x 40 x 4.0~40x40x4.0~40,40,4,8,4" & vbLf
    s = s & "50 x 50 x 2.5~50x50x2.5~50,50,2.5,5,2.5" & vbLf
    s = s & "50 x 50 x 3.0~50x50x3.0~50,50,3,6,3" & vbLf
    s = s & "50 x 50 x 4.0~50x50x4.0~50,50,4,8,4" & vbLf
    s = s & "50 x 50 x 5.0~50x50x5.0~50,50,5,10,5" & vbLf
    s = s & "60 x 60 x 3.0~60x60x3.0~60,60,3,6,3" & vbLf
    s = s & "60 x 60 x 4.0~60x60x4.0~60,60,4,8,4" & vbLf
    s = s & "60 x 60 x 5.0~60x60x5.0~60,60,5,10,5" & vbLf
    s = s & "70 x 70 x 3.0~70x70x3.0~70,70,3,6,3" & vbLf
    s = s & "70 x 70 x 4.0~70x70x4.0~70,70,4,8,4" & vbLf
    s = s & "70 x 70 x 5.0~70x70x5.0~70,70,5,10,5" & vbLf
    s = s & "80 x 80 x 3.0~80x80x3.0~80,80,3,6,3" & vbLf
    s = s & "80 x 80 x 4.0~80x80x4.0~80,80,4,8,4" & vbLf
    s = s & "80 x 80 x 5.0~80x80x5.0~80,80,5,10,5" & vbLf
    s = s & "80 x 80 x 6.0~80x80x6.0~80,80,6,12,6" & vbLf
    s = s & "90 x 90 x 4.0~90x90x4.0~90,90,4,8,4" & vbLf
    s = s & "90 x 90 x 5.0~90x90x5.0~90,90,5,10,5" & vbLf
    s = s & "90 x 90 x 6.0~90x90x6.0~90,90,6,12,6" & vbLf
    s = s & "100 x 100 x 4.0~100x100x4.0~100,100,4,8,4" & vbLf
    s = s & "100 x 100 x 5.0~100x100x5.0~100,100,5,10,5" & vbLf
    s = s & "100 x 100 x 6.0~100x100x6.0~100,100,6,12,6" & vbLf
    s = s & "100 x 100 x 8.0~100x100x8.0~100,100,8,20,12" & vbLf
    s = s & "120 x 120 x 5.0~120x120x5.0~120,120,5,10,5" & vbLf
    s = s & "120 x 120 x 6.0~120x120x6.0~120,120,6,12,6" & vbLf
    s = s & "120 x 120 x 8.0~120x120x8.0~120,120,8,20,12" & vbLf
    s = s & "140 x 140 x 5.0~140x140x5.0~140,140,5,10,5" & vbLf
    s = s & "140 x 140 x 6.0~140x140x6.0~140,140,6,12,6" & vbLf
    s = s & "140 x 140 x 8.0~140x140x8.0~140,140,8,20,12" & vbLf
    s = s & "150 x 150 x 5.0~150x150x5.0~150,150,5,10,5" & vbLf
    s = s & "150 x 150 x 6.0~150x150x6.0~150,150,6,12,6" & vbLf
    s = s & "150 x 150 x 8.0~150x150x8.0~150,150,8,20,12" & vbLf
    s = s & "150 x 150 x 10.0~150x150x10.0~150,150,10,25,15" & vbLf
    s = s & "160 x 160 x 6.0~160x160x6.0~160,160,6,12,6" & vbLf
    s = s & "160 x 160 x 8.0~160x160x8.0~160,160,8,20,12" & vbLf
    s = s & "160 x 160 x 10.0~160x160x10.0~160,160,10,25,15" & vbLf
    s = s & "180 x 180 x 6.0~180x180x6.0~180,180,6,12,6" & vbLf
    s = s & "180 x 180 x 8.0~180x180x8.0~180,180,8,20,12" & vbLf
    s = s & "180 x 180 x 10.0~180x180x10.0~180,180,10,25,15" & vbLf
    s = s & "200 x 200 x 6.0~200x200x6.0~200,200,6,12,6" & vbLf
    s = s & "200 x 200 x 8.0~200x200x8.0~200,200,8,20,12" & vbLf
    s = s & "200 x 200 x 10.0~200x200x10.0~200,200,10,25,15" & vbLf
    s = s & "200 x 200 x 12.5~200x200x12.5~200,200,12.5,37.5,25" & vbLf
    Cat31 = s
End Function

Private Function Cat32() As String
    Dim s As String
    s = s & "#EU_RHS|Europe (EN)|RHS - rectangular hollow section|RHS|EN 10219|S355J2H|RHS|mm|RHS" & vbLf
    s = s & "40 x 20 x 2.0~40x20x2.0~20,40,2,4,2" & vbLf
    s = s & "50 x 25 x 2.5~50x25x2.5~25,50,2.5,5,2.5" & vbLf
    s = s & "50 x 30 x 3.0~50x30x3.0~30,50,3,6,3" & vbLf
    s = s & "60 x 40 x 3.0~60x40x3.0~40,60,3,6,3" & vbLf
    s = s & "60 x 40 x 4.0~60x40x4.0~40,60,4,8,4" & vbLf
    s = s & "80 x 40 x 3.0~80x40x3.0~40,80,3,6,3" & vbLf
    s = s & "80 x 40 x 4.0~80x40x4.0~40,80,4,8,4" & vbLf
    s = s & "100 x 50 x 3.0~100x50x3.0~50,100,3,6,3" & vbLf
    s = s & "100 x 50 x 4.0~100x50x4.0~50,100,4,8,4" & vbLf
    s = s & "100 x 50 x 5.0~100x50x5.0~50,100,5,10,5" & vbLf
    s = s & "100 x 60 x 4.0~100x60x4.0~60,100,4,8,4" & vbLf
    s = s & "100 x 60 x 5.0~100x60x5.0~60,100,5,10,5" & vbLf
    s = s & "120 x 60 x 4.0~120x60x4.0~60,120,4,8,4" & vbLf
    s = s & "120 x 60 x 5.0~120x60x5.0~60,120,5,10,5" & vbLf
    s = s & "120 x 80 x 5.0~120x80x5.0~80,120,5,10,5" & vbLf
    s = s & "120 x 80 x 6.0~120x80x6.0~80,120,6,12,6" & vbLf
    s = s & "150 x 100 x 5.0~150x100x5.0~100,150,5,10,5" & vbLf
    s = s & "150 x 100 x 6.0~150x100x6.0~100,150,6,12,6" & vbLf
    s = s & "150 x 100 x 8.0~150x100x8.0~100,150,8,20,12" & vbLf
    s = s & "200 x 100 x 6.0~200x100x6.0~100,200,6,12,6" & vbLf
    s = s & "200 x 100 x 8.0~200x100x8.0~100,200,8,20,12" & vbLf
    s = s & "200 x 100 x 10.0~200x100x10.0~100,200,10,25,15" & vbLf
    Cat32 = s
End Function

Private Function Cat33() As String
    Dim s As String
    s = s & "#EU_PIPEM|Europe (EN)|Pipe, medium|Pipe medium|EN 10255|S195T|CHS|mm|Pipe medium" & vbLf
    s = s & "DN15  21.3 x 2.6~DN15_21.3x2.6~21.3,2.6" & vbLf
    s = s & "DN20  26.9 x 2.6~DN20_26.9x2.6~26.9,2.6" & vbLf
    s = s & "DN25  33.7 x 3.2~DN25_33.7x3.2~33.7,3.2" & vbLf
    s = s & "DN32  42.4 x 3.2~DN32_42.4x3.2~42.4,3.2" & vbLf
    s = s & "DN40  48.3 x 3.2~DN40_48.3x3.2~48.3,3.2" & vbLf
    s = s & "DN50  60.3 x 3.6~DN50_60.3x3.6~60.3,3.6" & vbLf
    s = s & "DN65  76.1 x 3.6~DN65_76.1x3.6~76.1,3.6" & vbLf
    s = s & "DN80  88.9 x 4.0~DN80_88.9x4.0~88.9,4" & vbLf
    s = s & "DN100  114.3 x 4.5~DN100_114.3x4.5~114.3,4.5" & vbLf
    s = s & "DN125  139.7 x 5.0~DN125_139.7x5.0~139.7,5" & vbLf
    s = s & "DN150  165.1 x 5.0~DN150_165.1x5.0~165.1,5" & vbLf
    Cat33 = s
End Function

Private Function Cat34() As String
    Dim s As String
    s = s & "#EU_PIPEH|Europe (EN)|Pipe, heavy|Pipe heavy|EN 10255|S195T|CHS|mm|Pipe heavy" & vbLf
    s = s & "DN15  21.3 x 3.2~DN15_21.3x3.2~21.3,3.2" & vbLf
    s = s & "DN20  26.9 x 3.2~DN20_26.9x3.2~26.9,3.2" & vbLf
    s = s & "DN25  33.7 x 4.0~DN25_33.7x4.0~33.7,4" & vbLf
    s = s & "DN32  42.4 x 4.0~DN32_42.4x4.0~42.4,4" & vbLf
    s = s & "DN40  48.3 x 4.0~DN40_48.3x4.0~48.3,4" & vbLf
    s = s & "DN50  60.3 x 4.5~DN50_60.3x4.5~60.3,4.5" & vbLf
    s = s & "DN65  76.1 x 4.5~DN65_76.1x4.5~76.1,4.5" & vbLf
    s = s & "DN80  88.9 x 5.0~DN80_88.9x5.0~88.9,5" & vbLf
    s = s & "DN100  114.3 x 5.4~DN100_114.3x5.4~114.3,5.4" & vbLf
    s = s & "DN125  139.7 x 5.4~DN125_139.7x5.4~139.7,5.4" & vbLf
    s = s & "DN150  165.1 x 5.4~DN150_165.1x5.4~165.1,5.4" & vbLf
    Cat34 = s
End Function

Private Function Cat35() As String
    Dim s As String
    s = s & "#EU_DUCTC|Europe (EN)|Duct, round (spiral)|Duct round|EN 1506|Galvanised steel|DUCTC|mm|Duct round" & vbLf
    s = s & "80~80~80,0.5" & vbLf
    s = s & "100~100~100,0.5" & vbLf
    s = s & "125~125~125,0.5" & vbLf
    s = s & "150~150~150,0.5" & vbLf
    s = s & "160~160~160,0.5" & vbLf
    s = s & "200~200~200,0.5" & vbLf
    s = s & "250~250~250,0.6" & vbLf
    s = s & "315~315~315,0.6" & vbLf
    s = s & "355~355~355,0.6" & vbLf
    s = s & "400~400~400,0.6" & vbLf
    s = s & "450~450~450,0.6" & vbLf
    s = s & "500~500~500,0.8" & vbLf
    s = s & "560~560~560,0.8" & vbLf
    s = s & "630~630~630,0.8" & vbLf
    s = s & "710~710~710,0.8" & vbLf
    s = s & "800~800~800,1" & vbLf
    s = s & "900~900~900,1" & vbLf
    s = s & "1000~1000~1000,1" & vbLf
    s = s & "1120~1120~1120,1" & vbLf
    s = s & "1250~1250~1250,1" & vbLf
    Cat35 = s
End Function

Private Function Cat36() As String
    Dim s As String
    s = s & "#EU_DUCTR|Europe (EN)|Duct, rectangular|Duct rectangular|EN 1505|Galvanised steel|DUCTR|mm|Duct rectangular" & vbLf
    s = s & "200 x 100~200x100~200,100,0.6,0.6" & vbLf
    s = s & "200 x 150~200x150~200,150,0.6,0.6" & vbLf
    s = s & "250 x 150~250x150~250,150,0.6,0.6" & vbLf
    s = s & "300 x 150~300x150~300,150,0.6,0.6" & vbLf
    s = s & "300 x 200~300x200~300,200,0.6,0.6" & vbLf
    s = s & "400 x 200~400x200~400,200,0.6,0.6" & vbLf
    s = s & "400 x 300~400x300~400,300,0.6,0.6" & vbLf
    s = s & "500 x 250~500x250~500,250,0.6,0.6" & vbLf
    s = s & "500 x 300~500x300~500,300,0.6,0.6" & vbLf
    s = s & "600 x 300~600x300~600,300,0.6,0.6" & vbLf
    s = s & "600 x 400~600x400~600,400,0.6,0.6" & vbLf
    s = s & "800 x 400~800x400~800,400,0.8,0.8" & vbLf
    s = s & "800 x 500~800x500~800,500,0.8,0.8" & vbLf
    s = s & "1000 x 500~1000x500~1000,500,0.8,0.8" & vbLf
    s = s & "1200 x 600~1200x600~1200,600,1,1" & vbLf
    Cat36 = s
End Function

Private Function Cat37() As String
    Dim s As String
    s = s & "#EU_DUCTO|Europe (EN)|Duct, flat oval|Duct flat oval|EN 13180|Galvanised steel|DUCTO|mm|Duct flat oval" & vbLf
    s = s & "200 x 100~200x100~200,100,0.6" & vbLf
    s = s & "300 x 100~300x100~300,100,0.6" & vbLf
    s = s & "300 x 150~300x150~300,150,0.6" & vbLf
    s = s & "400 x 150~400x150~400,150,0.6" & vbLf
    s = s & "400 x 200~400x200~400,200,0.6" & vbLf
    s = s & "500 x 200~500x200~500,200,0.6" & vbLf
    s = s & "500 x 250~500x250~500,250,0.6" & vbLf
    s = s & "600 x 250~600x250~600,250,0.6" & vbLf
    s = s & "600 x 300~600x300~600,300,0.6" & vbLf
    s = s & "800 x 300~800x300~800,300,0.8" & vbLf
    s = s & "800 x 400~800x400~800,400,0.8" & vbLf
    s = s & "1000 x 400~1000x400~1000,400,0.8" & vbLf
    Cat37 = s
End Function

Private Function Cat38() As String
    Dim s As String
    s = s & "#EU_IPE|Europe (EN)|IPE - I beam|IPE|EN 10365|S275JR|I|mm|" & vbLf
    s = s & "IPE 80~IPE80~80,46,5.2,3.8,5" & vbLf
    s = s & "IPE 100~IPE100~100,55,5.7,4.1,7" & vbLf
    s = s & "IPE 120~IPE120~120,64,6.3,4.4,7" & vbLf
    s = s & "IPE 140~IPE140~140,73,6.9,4.7,7" & vbLf
    s = s & "IPE 160~IPE160~160,82,7.4,5,9" & vbLf
    s = s & "IPE 180~IPE180~180,91,8,5.3,9" & vbLf
    s = s & "IPE 200~IPE200~200,100,8.5,5.6,12" & vbLf
    s = s & "IPE 220~IPE220~220,110,9.2,5.9,12" & vbLf
    s = s & "IPE 240~IPE240~240,120,9.8,6.2,15" & vbLf
    s = s & "IPE 270~IPE270~270,135,10.2,6.6,15" & vbLf
    s = s & "IPE 300~IPE300~300,150,10.7,7.1,15" & vbLf
    s = s & "IPE 330~IPE330~330,160,11.5,7.5,18" & vbLf
    s = s & "IPE 360~IPE360~360,170,12.7,8,18" & vbLf
    s = s & "IPE 400~IPE400~400,180,13.5,8.6,21" & vbLf
    s = s & "IPE 450~IPE450~450,190,14.6,9.4,21" & vbLf
    s = s & "IPE 500~IPE500~500,200,16,10.2,21" & vbLf
    s = s & "IPE 550~IPE550~550,210,17.2,11.1,24" & vbLf
    s = s & "IPE 600~IPE600~600,220,19,12,24" & vbLf
    Cat38 = s
End Function

Private Function Cat39() As String
    Dim s As String
    s = s & "#EU_IPN|Europe (EN)|IPN - I beam, tapered flanges|IPN|EN 10365|S275JR|IT|mm|IPN" & vbLf
    s = s & "IPN 80~IPN80~80,42,5.9,3.9,3.9,2.3,14" & vbLf
    s = s & "IPN 100~IPN100~100,50,6.8,4.5,4.5,2.7,14" & vbLf
    s = s & "IPN 120~IPN120~120,58,7.7,5.1,5.1,3.1,14" & vbLf
    s = s & "IPN 140~IPN140~140,66,8.6,5.7,5.7,3.4,14" & vbLf
    s = s & "IPN 160~IPN160~160,74,9.5,6.3,6.3,3.8,14" & vbLf
    s = s & "IPN 180~IPN180~180,82,10.4,6.9,6.9,4.1,14" & vbLf
    s = s & "IPN 200~IPN200~200,90,11.3,7.5,7.5,4.5,14" & vbLf
    s = s & "IPN 220~IPN220~220,98,12.2,8.1,8.1,4.9,14" & vbLf
    s = s & "IPN 240~IPN240~240,106,13.1,8.7,8.7,5.2,14" & vbLf
    s = s & "IPN 260~IPN260~260,113,14.1,9.4,9.4,5.6,14" & vbLf
    s = s & "IPN 280~IPN280~280,119,15.2,10.1,10.1,6.1,14" & vbLf
    s = s & "IPN 300~IPN300~300,125,16.2,10.8,10.8,6.5,14" & vbLf
    Cat39 = s
End Function

Private Function Cat40() As String
    Dim s As String
    s = s & "#EU_HEA|Europe (EN)|HEA - wide flange beam|HEA|EN 10365|S275JR|I|mm|" & vbLf
    s = s & "HEA 100~HEA100~96,100,8,5,12" & vbLf
    s = s & "HEA 120~HEA120~114,120,8,5,12" & vbLf
    s = s & "HEA 140~HEA140~133,140,8.5,5.5,12" & vbLf
    s = s & "HEA 160~HEA160~152,160,9,6,15" & vbLf
    s = s & "HEA 180~HEA180~171,180,9.5,6,15" & vbLf
    s = s & "HEA 200~HEA200~190,200,10,6.5,18" & vbLf
    s = s & "HEA 220~HEA220~210,220,11,7,18" & vbLf
    s = s & "HEA 240~HEA240~230,240,12,7.5,21" & vbLf
    s = s & "HEA 260~HEA260~250,260,12.5,7.5,24" & vbLf
    s = s & "HEA 280~HEA280~270,280,13,8,24" & vbLf
    s = s & "HEA 300~HEA300~290,300,14,8.5,27" & vbLf
    s = s & "HEA 320~HEA320~310,300,15.5,9,27" & vbLf
    s = s & "HEA 340~HEA340~330,300,16.5,9.5,27" & vbLf
    s = s & "HEA 360~HEA360~350,300,17.5,10,27" & vbLf
    s = s & "HEA 400~HEA400~390,300,19,11,27" & vbLf
    Cat40 = s
End Function

Private Function Cat41() As String
    Dim s As String
    s = s & "#EU_HEB|Europe (EN)|HEB - wide flange beam|HEB|EN 10365|S275JR|I|mm|" & vbLf
    s = s & "HEB 100~HEB100~100,100,10,6,12" & vbLf
    s = s & "HEB 120~HEB120~120,120,11,6.5,12" & vbLf
    s = s & "HEB 140~HEB140~140,140,12,7,12" & vbLf
    s = s & "HEB 160~HEB160~160,160,13,8,15" & vbLf
    s = s & "HEB 180~HEB180~180,180,14,8.5,15" & vbLf
    s = s & "HEB 200~HEB200~200,200,15,9,18" & vbLf
    s = s & "HEB 220~HEB220~220,220,16,9.5,18" & vbLf
    s = s & "HEB 240~HEB240~240,240,17,10,21" & vbLf
    s = s & "HEB 260~HEB260~260,260,17.5,10,24" & vbLf
    s = s & "HEB 280~HEB280~280,280,18,10.5,24" & vbLf
    s = s & "HEB 300~HEB300~300,300,19,11,27" & vbLf
    s = s & "HEB 320~HEB320~320,300,20.5,11.5,27" & vbLf
    s = s & "HEB 340~HEB340~340,300,21.5,12,27" & vbLf
    s = s & "HEB 360~HEB360~360,300,22.5,12.5,27" & vbLf
    s = s & "HEB 400~HEB400~400,300,24,13.5,27" & vbLf
    Cat41 = s
End Function

Private Function Cat42() As String
    Dim s As String
    s = s & "#EU_HEM|Europe (EN)|HEM - heavy wide flange beam|HEM|EN 10365|S275JR|I|mm|HEM" & vbLf
    s = s & "HEM 100~HEM100~120,106,20,12,12" & vbLf
    s = s & "HEM 120~HEM120~140,126,21,12.5,12" & vbLf
    s = s & "HEM 140~HEM140~160,146,22,13,12" & vbLf
    s = s & "HEM 160~HEM160~180,166,23,14,15" & vbLf
    s = s & "HEM 180~HEM180~200,186,24,14.5,15" & vbLf
    s = s & "HEM 200~HEM200~220,206,25,15,18" & vbLf
    s = s & "HEM 220~HEM220~240,226,26,15.5,18" & vbLf
    s = s & "HEM 240~HEM240~270,248,32,18,21" & vbLf
    s = s & "HEM 260~HEM260~290,268,32.5,18,24" & vbLf
    s = s & "HEM 280~HEM280~310,288,33,18.5,24" & vbLf
    s = s & "HEM 300~HEM300~340,310,39,21,27" & vbLf
    Cat42 = s
End Function

Private Function Cat43() As String
    Dim s As String
    s = s & "#EU_UPN|Europe (EN)|UPN - channel, tapered flanges|UPN|EN 10365|S275JR|C|mm|" & vbLf
    s = s & "UPN 80~UPN80~80,45,8,6,8,4,8" & vbLf
    s = s & "UPN 100~UPN100~100,50,8.5,6,8.5,4.5,8" & vbLf
    s = s & "UPN 120~UPN120~120,55,9,7,9,4.5,8" & vbLf
    s = s & "UPN 140~UPN140~140,60,10,7,10,5,8" & vbLf
    s = s & "UPN 160~UPN160~160,65,10.5,7.5,10.5,5.5,8" & vbLf
    s = s & "UPN 180~UPN180~180,70,11,8,11,5.5,8" & vbLf
    s = s & "UPN 200~UPN200~200,75,11.5,8.5,11.5,6,8" & vbLf
    s = s & "UPN 220~UPN220~220,80,12.5,9,12.5,6.5,8" & vbLf
    s = s & "UPN 240~UPN240~240,85,13,9.5,13,6.5,8" & vbLf
    s = s & "UPN 260~UPN260~260,90,14,10,14,7,8" & vbLf
    s = s & "UPN 280~UPN280~280,95,15,10,15,7.5,8" & vbLf
    s = s & "UPN 300~UPN300~300,100,16,10,16,8,8" & vbLf
    Cat43 = s
End Function

Private Function Cat44() As String
    Dim s As String
    s = s & "#EU_UPE|Europe (EN)|UPE - channel, parallel flanges|UPE|EN 10365|S275JR|C|mm|UPE" & vbLf
    s = s & "UPE 80~UPE80~80,50,7,4,10,0,0" & vbLf
    s = s & "UPE 100~UPE100~100,55,7.5,4.5,10,0,0" & vbLf
    s = s & "UPE 120~UPE120~120,60,8,5,12,0,0" & vbLf
    s = s & "UPE 140~UPE140~140,65,9,5,12,0,0" & vbLf
    s = s & "UPE 160~UPE160~160,70,9.5,5.5,12,0,0" & vbLf
    s = s & "UPE 180~UPE180~180,75,10.5,5.5,12,0,0" & vbLf
    s = s & "UPE 200~UPE200~200,80,11,6,13,0,0" & vbLf
    s = s & "UPE 220~UPE220~220,85,12,6.5,13,0,0" & vbLf
    s = s & "UPE 240~UPE240~240,90,12.5,7,15,0,0" & vbLf
    s = s & "UPE 270~UPE270~270,95,13.5,7.5,15,0,0" & vbLf
    s = s & "UPE 300~UPE300~300,100,15,9.5,15,0,0" & vbLf
    Cat44 = s
End Function

Private Function Cat45() As String
    Dim s As String
    s = s & "#EU_LEQ|Europe (EN)|L - equal angle|L equal|EN 10056-1|S275JR|L|mm|L equal" & vbLf
    s = s & "20 x 20 x 3~20x20x3~20,20,3,3.5,1.75" & vbLf
    s = s & "25 x 25 x 3~25x25x3~25,25,3,3.5,1.75" & vbLf
    s = s & "25 x 25 x 4~25x25x4~25,25,4,3.5,1.75" & vbLf
    s = s & "30 x 30 x 3~30x30x3~30,30,3,5,2.4" & vbLf
    s = s & "30 x 30 x 4~30x30x4~30,30,4,5,2.5" & vbLf
    s = s & "40 x 40 x 4~40x40x4~40,40,4,6,3" & vbLf
    s = s & "40 x 40 x 5~40x40x5~40,40,5,6,3" & vbLf
    s = s & "45 x 45 x 4.5~45x45x4.5~45,45,4.5,7,3.5" & vbLf
    s = s & "50 x 50 x 5~50x50x5~50,50,5,7,3.5" & vbLf
    s = s & "50 x 50 x 6~50x50x6~50,50,6,7,3.5" & vbLf
    s = s & "60 x 60 x 6~60x60x6~60,60,6,8,4" & vbLf
    s = s & "60 x 60 x 8~60x60x8~60,60,8,8,4" & vbLf
    s = s & "70 x 70 x 7~70x70x7~70,70,7,9,4.5" & vbLf
    s = s & "80 x 80 x 8~80x80x8~80,80,8,10,5" & vbLf
    s = s & "90 x 90 x 9~90x90x9~90,90,9,11,5.5" & vbLf
    s = s & "100 x 100 x 10~100x100x10~100,100,10,12,6" & vbLf
    s = s & "100 x 100 x 12~100x100x12~100,100,12,12,6" & vbLf
    s = s & "120 x 120 x 10~120x120x10~120,120,10,13,6.5" & vbLf
    s = s & "120 x 120 x 12~120x120x12~120,120,12,13,6.5" & vbLf
    s = s & "150 x 150 x 12~150x150x12~150,150,12,16,8" & vbLf
    s = s & "150 x 150 x 15~150x150x15~150,150,15,16,8" & vbLf
    s = s & "200 x 200 x 16~200x200x16~200,200,16,18,9" & vbLf
    s = s & "200 x 200 x 20~200x200x20~200,200,20,18,9" & vbLf
    Cat45 = s
End Function

Private Function Cat46() As String
    Dim s As String
    s = s & "#EU_LUN|Europe (EN)|L - unequal angle|L unequal|EN 10056-1|S275JR|L|mm|L unequal" & vbLf
    s = s & "40 x 20 x 4~40x20x4~40,20,4,6,3" & vbLf
    s = s & "60 x 40 x 6~60x40x6~60,40,6,8,4" & vbLf
    s = s & "80 x 40 x 6~80x40x6~80,40,6,10,4.8" & vbLf
    s = s & "100 x 50 x 6~100x50x6~100,50,6,12,4.8" & vbLf
    s = s & "100 x 50 x 8~100x50x8~100,50,8,12,6" & vbLf
    s = s & "100 x 65 x 7~100x65x7~100,65,7,12,5.6" & vbLf
    s = s & "120 x 80 x 8~120x80x8~120,80,8,13,6.4" & vbLf
    s = s & "150 x 75 x 9~150x75x9~150,75,9,16,7.2" & vbLf
    s = s & "150 x 90 x 10~150x90x10~150,90,10,16,8" & vbLf
    s = s & "200 x 100 x 10~200x100x10~200,100,10,18,8" & vbLf
    Cat46 = s
End Function

Private Function Cat47() As String
    Dim s As String
    s = s & "#EU_CFA|Europe (EN)|Cold-formed angle (press-braked)|CF angle|EN 10162|S235JR|LCF|mm|CF angle" & vbLf
    s = s & "30 x 30 x 2~30x30x2~30,30,2,3" & vbLf
    s = s & "40 x 40 x 3~40x40x3~40,40,3,4.5" & vbLf
    s = s & "50 x 50 x 3~50x50x3~50,50,3,4.5" & vbLf
    s = s & "50 x 50 x 4~50x50x4~50,50,4,6" & vbLf
    s = s & "60 x 60 x 4~60x60x4~60,60,4,6" & vbLf
    s = s & "70 x 70 x 5~70x70x5~70,70,5,7.5" & vbLf
    s = s & "80 x 80 x 4~80x80x4~80,80,4,6" & vbLf
    s = s & "80 x 80 x 6~80x80x6~80,80,6,9" & vbLf
    s = s & "100 x 100 x 5~100x100x5~100,100,5,7.5" & vbLf
    s = s & "100 x 100 x 6~100x100x6~100,100,6,9" & vbLf
    s = s & "120 x 120 x 6~120x120x6~120,120,6,9" & vbLf
    s = s & "150 x 150 x 8~150x150x8~150,150,8,12" & vbLf
    Cat47 = s
End Function

Private Function Cat48() As String
    Dim s As String
    s = s & "#EU_CFC|Europe (EN)|Cold-formed channel (press-braked)|CF channel|EN 10162|S235JR|CCF|mm|CF channel" & vbLf
    s = s & "50 x 30 x 3~50x30x3~50,30,3,4.5" & vbLf
    s = s & "80 x 40 x 3~80x40x3~80,40,3,4.5" & vbLf
    s = s & "100 x 50 x 4~100x50x4~100,50,4,6" & vbLf
    s = s & "120 x 60 x 4~120x60x4~120,60,4,6" & vbLf
    s = s & "140 x 60 x 5~140x60x5~140,60,5,7.5" & vbLf
    s = s & "160 x 80 x 5~160x80x5~160,80,5,7.5" & vbLf
    s = s & "200 x 80 x 6~200x80x6~200,80,6,9" & vbLf
    Cat48 = s
End Function

Private Function Cat49() As String
    Dim s As String
    s = s & "#EU_STRUT|Europe (EN)|Strut channel|Strut|Unistrut type|Pre-galvanised|STRUT|mm|Strut" & vbLf
    s = s & "41 x 41 x 2.5 (P1000)~41x41x2.5~41.3,41.3,2.5,22,9,1" & vbLf
    s = s & "41 x 21 x 2.5 (P3300)~41x21x2.5~41.3,21,2.5,22,7,1" & vbLf
    s = s & "41 x 41 x 1.5~41x41x1.5~41.3,41.3,1.5,22,9,1" & vbLf
    s = s & "41 x 21 x 1.5~41x21x1.5~41.3,21,1.5,22,7,1" & vbLf
    Cat49 = s
End Function

Private Function Cat50() As String
    Dim s As String
    s = s & "#EU_STRUT2|Europe (EN)|Strut channel, back-to-back|Strut back-to-back|Unistrut type|Pre-galvanised|STRUT2|mm|Strut back-to-back" & vbLf
    s = s & "41 x 82 x 2.5 (P1001)~41x82x2.5~41.3,41.3,2.5,22,9,1" & vbLf
    s = s & "41 x 42 x 2.5 (P3301)~41x42x2.5~41.3,21,2.5,22,7,1" & vbLf
    Cat50 = s
End Function

Private Function Cat51() As String
    Dim s As String
    s = s & "#EU_FLAT|Europe (EN)|Flat bar|Flat bar|EN 10058|S275JR|FLAT|mm|Flat bar" & vbLf
    s = s & "20 x 3~20x3~20,3" & vbLf
    s = s & "20 x 5~20x5~20,5" & vbLf
    s = s & "25 x 3~25x3~25,3" & vbLf
    s = s & "25 x 5~25x5~25,5" & vbLf
    s = s & "25 x 6~25x6~25,6" & vbLf
    s = s & "32 x 5~32x5~32,5" & vbLf
    s = s & "32 x 6~32x6~32,6" & vbLf
    s = s & "40 x 5~40x5~40,5" & vbLf
    s = s & "40 x 6~40x6~40,6" & vbLf
    s = s & "40 x 10~40x10~40,10" & vbLf
    s = s & "50 x 5~50x5~50,5" & vbLf
    s = s & "50 x 6~50x6~50,6" & vbLf
    s = s & "50 x 8~50x8~50,8" & vbLf
    s = s & "50 x 10~50x10~50,10" & vbLf
    s = s & "65 x 6~65x6~65,6" & vbLf
    s = s & "65 x 10~65x10~65,10" & vbLf
    s = s & "75 x 6~75x6~75,6" & vbLf
    s = s & "75 x 8~75x8~75,8" & vbLf
    s = s & "75 x 10~75x10~75,10" & vbLf
    s = s & "75 x 12~75x12~75,12" & vbLf
    s = s & "100 x 6~100x6~100,6" & vbLf
    s = s & "100 x 8~100x8~100,8" & vbLf
    s = s & "100 x 10~100x10~100,10" & vbLf
    s = s & "100 x 12~100x12~100,12" & vbLf
    s = s & "100 x 16~100x16~100,16" & vbLf
    s = s & "130 x 10~130x10~130,10" & vbLf
    s = s & "150 x 10~150x10~150,10" & vbLf
    s = s & "150 x 12~150x12~150,12" & vbLf
    s = s & "150 x 16~150x16~150,16" & vbLf
    s = s & "200 x 10~200x10~200,10" & vbLf
    s = s & "200 x 12~200x12~200,12" & vbLf
    s = s & "200 x 16~200x16~200,16" & vbLf
    s = s & "200 x 20~200x20~200,20" & vbLf
    Cat51 = s
End Function

Private Function Cat52() As String
    Dim s As String
    s = s & "#EU_RBAR|Europe (EN)|Round bar|Round bar|EN 10060|S275JR|RBAR|mm|Round bar" & vbLf
    s = s & "10~10~10" & vbLf
    s = s & "12~12~12" & vbLf
    s = s & "16~16~16" & vbLf
    s = s & "20~20~20" & vbLf
    s = s & "25~25~25" & vbLf
    s = s & "30~30~30" & vbLf
    s = s & "32~32~32" & vbLf
    s = s & "40~40~40" & vbLf
    s = s & "50~50~50" & vbLf
    s = s & "60~60~60" & vbLf
    s = s & "75~75~75" & vbLf
    s = s & "100~100~100" & vbLf
    Cat52 = s
End Function

Private Function Cat53() As String
    Dim s As String
    s = s & "#EU_SBAR|Europe (EN)|Square bar|Square bar|EN 10059|S275JR|SBAR|mm|Square bar" & vbLf
    s = s & "10~10~10" & vbLf
    s = s & "12~12~12" & vbLf
    s = s & "16~16~16" & vbLf
    s = s & "20~20~20" & vbLf
    s = s & "25~25~25" & vbLf
    s = s & "32~32~32" & vbLf
    s = s & "40~40~40" & vbLf
    s = s & "50~50~50" & vbLf
    Cat53 = s
End Function

Private Function Cat54() As String
    Dim s As String
    s = s & "#EU_C24|Europe (EN)|Timber, sawn C24|Timber C24|EN 336|C24|TIMBER|mm|Timber C24" & vbLf
    s = s & "75 x 47~75x47~47,75,0" & vbLf
    s = s & "100 x 47~100x47~47,100,0" & vbLf
    s = s & "125 x 47~125x47~47,125,0" & vbLf
    s = s & "150 x 47~150x47~47,150,0" & vbLf
    s = s & "175 x 47~175x47~47,175,0" & vbLf
    s = s & "200 x 47~200x47~47,200,0" & vbLf
    s = s & "225 x 47~225x47~47,225,0" & vbLf
    s = s & "250 x 47~250x47~47,250,0" & vbLf
    s = s & "150 x 63~150x63~63,150,0" & vbLf
    s = s & "200 x 63~200x63~63,200,0" & vbLf
    s = s & "150 x 75~150x75~75,150,0" & vbLf
    s = s & "200 x 75~200x75~75,200,0" & vbLf
    s = s & "225 x 75~225x75~75,225,0" & vbLf
    s = s & "100 x 100~100x100~100,100,0" & vbLf
    s = s & "200 x 100~200x100~100,200,0" & vbLf
    s = s & "150 x 150~150x150~150,150,0" & vbLf
    Cat54 = s
End Function

Private Function Cat55() As String
    Dim s As String
    s = s & "#EU_CLS|Europe (EN)|Timber, CLS (eased edges)|Timber CLS|EN 336|C16|TIMBER|mm|Timber CLS" & vbLf
    s = s & "63 x 38~63x38~38,63,3" & vbLf
    s = s & "89 x 38~89x38~38,89,3" & vbLf
    s = s & "140 x 38~140x38~38,140,3" & vbLf
    Cat55 = s
End Function

Private Function Cat56() As String
    Dim s As String
    s = s & "#EU_LVL|Europe (EN)|LVL beam (Kerto S type)|LVL|EN 14374|LVL 48 P|TIMBER|mm|LVL" & vbLf
    s = s & "200 x 45~200x45~45,200,0" & vbLf
    s = s & "260 x 45~260x45~45,260,0" & vbLf
    s = s & "300 x 45~300x45~45,300,0" & vbLf
    s = s & "360 x 45~360x45~45,360,0" & vbLf
    s = s & "300 x 63~300x63~63,300,0" & vbLf
    s = s & "360 x 63~360x63~63,360,0" & vbLf
    s = s & "400 x 75~400x75~75,400,0" & vbLf
    s = s & "450 x 75~450x75~75,450,0" & vbLf
    Cat56 = s
End Function

Private Function Cat57() As String
    Dim s As String
    s = s & "#EU_GLULAM|Europe (EN)|Glulam beam|Glulam|EN 14080|GL24h|TIMBER|mm|Glulam" & vbLf
    s = s & "160 x 90~160x90~90,160,0" & vbLf
    s = s & "200 x 90~200x90~90,200,0" & vbLf
    s = s & "240 x 115~240x115~115,240,0" & vbLf
    s = s & "280 x 115~280x115~115,280,0" & vbLf
    s = s & "320 x 140~320x140~140,320,0" & vbLf
    s = s & "360 x 140~360x140~140,360,0" & vbLf
    s = s & "400 x 160~400x160~160,400,0" & vbLf
    s = s & "480 x 160~480x160~160,480,0" & vbLf
    s = s & "600 x 200~600x200~200,600,0" & vbLf
    Cat57 = s
End Function

Private Function Cat58() As String
    Dim s As String
    s = s & "#EU_IJOIST|Europe (EN)|I-joist|I-joist|ETA (typical)|Typical|I|mm|I-joist" & vbLf
    s = s & "200 x 45~200x45~200,45,45,10,0" & vbLf
    s = s & "220 x 45~220x45~220,45,45,10,0" & vbLf
    s = s & "240 x 45~240x45~240,45,45,10,0" & vbLf
    s = s & "300 x 45~300x45~300,45,45,10,0" & vbLf
    s = s & "240 x 58~240x58~240,58,45,10,0" & vbLf
    s = s & "300 x 58~300x58~300,58,45,10,0" & vbLf
    s = s & "360 x 58~360x58~360,58,45,10,0" & vbLf
    s = s & "300 x 89~300x89~300,89,45,10,0" & vbLf
    s = s & "400 x 89~400x89~400,89,45,10,0" & vbLf
    Cat58 = s
End Function

Private Function Cat59() As String
    Dim s As String
    s = s & "#US_PIPE40|USA (AISC / ASME)|Pipe, Schedule 40|Pipe Sch 40|ASME B36.10M|A53 Gr B|CHS|in|Pipe" & vbLf
    s = s & "NPS 1/8 Sch 40~NPS0.125_Sch40~0.405,0.068" & vbLf
    s = s & "NPS 1/4 Sch 40~NPS0.25_Sch40~0.54,0.088" & vbLf
    s = s & "NPS 3/8 Sch 40~NPS0.375_Sch40~0.675,0.091" & vbLf
    s = s & "NPS 1/2 Sch 40~NPS0.5_Sch40~0.84,0.109" & vbLf
    s = s & "NPS 3/4 Sch 40~NPS0.75_Sch40~1.05,0.113" & vbLf
    s = s & "NPS 1 Sch 40~NPS1_Sch40~1.315,0.133" & vbLf
    s = s & "NPS 1-1/4 Sch 40~NPS1.25_Sch40~1.66,0.14" & vbLf
    s = s & "NPS 1-1/2 Sch 40~NPS1.5_Sch40~1.9,0.145" & vbLf
    s = s & "NPS 2 Sch 40~NPS2_Sch40~2.375,0.154" & vbLf
    s = s & "NPS 2-1/2 Sch 40~NPS2.5_Sch40~2.875,0.203" & vbLf
    s = s & "NPS 3 Sch 40~NPS3_Sch40~3.5,0.216" & vbLf
    s = s & "NPS 4 Sch 40~NPS4_Sch40~4.5,0.237" & vbLf
    s = s & "NPS 5 Sch 40~NPS5_Sch40~5.563,0.258" & vbLf
    s = s & "NPS 6 Sch 40~NPS6_Sch40~6.625,0.28" & vbLf
    s = s & "NPS 8 Sch 40~NPS8_Sch40~8.625,0.322" & vbLf
    s = s & "NPS 10 Sch 40~NPS10_Sch40~10.75,0.365" & vbLf
    s = s & "NPS 12 Sch 40~NPS12_Sch40~12.75,0.406" & vbLf
    Cat59 = s
End Function

Private Function Cat60() As String
    Dim s As String
    s = s & "#US_PIPE80|USA (AISC / ASME)|Pipe, Schedule 80|Pipe Sch 80|ASME B36.10M|A53 Gr B|CHS|in|Pipe" & vbLf
    s = s & "NPS 1/8 Sch 80~NPS0.125_Sch80~0.405,0.095" & vbLf
    s = s & "NPS 1/4 Sch 80~NPS0.25_Sch80~0.54,0.119" & vbLf
    s = s & "NPS 3/8 Sch 80~NPS0.375_Sch80~0.675,0.126" & vbLf
    s = s & "NPS 1/2 Sch 80~NPS0.5_Sch80~0.84,0.147" & vbLf
    s = s & "NPS 3/4 Sch 80~NPS0.75_Sch80~1.05,0.154" & vbLf
    s = s & "NPS 1 Sch 80~NPS1_Sch80~1.315,0.179" & vbLf
    s = s & "NPS 1-1/4 Sch 80~NPS1.25_Sch80~1.66,0.191" & vbLf
    s = s & "NPS 1-1/2 Sch 80~NPS1.5_Sch80~1.9,0.2" & vbLf
    s = s & "NPS 2 Sch 80~NPS2_Sch80~2.375,0.218" & vbLf
    s = s & "NPS 2-1/2 Sch 80~NPS2.5_Sch80~2.875,0.276" & vbLf
    s = s & "NPS 3 Sch 80~NPS3_Sch80~3.5,0.3" & vbLf
    s = s & "NPS 4 Sch 80~NPS4_Sch80~4.5,0.337" & vbLf
    s = s & "NPS 5 Sch 80~NPS5_Sch80~5.563,0.375" & vbLf
    s = s & "NPS 6 Sch 80~NPS6_Sch80~6.625,0.432" & vbLf
    s = s & "NPS 8 Sch 80~NPS8_Sch80~8.625,0.5" & vbLf
    s = s & "NPS 10 Sch 80~NPS10_Sch80~10.75,0.594" & vbLf
    s = s & "NPS 12 Sch 80~NPS12_Sch80~12.75,0.688" & vbLf
    Cat60 = s
End Function

Private Function Cat61() As String
    Dim s As String
    s = s & "#US_DUCTC|USA (AISC / ASME)|Duct, round (spiral)|Duct round|SMACNA|Galvanised steel|DUCTC|in|Duct round" & vbLf
    s = s & "4 in (26 ga)~4in_26ga~4,0.0217" & vbLf
    s = s & "5 in (26 ga)~5in_26ga~5,0.0217" & vbLf
    s = s & "6 in (26 ga)~6in_26ga~6,0.0217" & vbLf
    s = s & "7 in (26 ga)~7in_26ga~7,0.0217" & vbLf
    s = s & "8 in (26 ga)~8in_26ga~8,0.0217" & vbLf
    s = s & "9 in (26 ga)~9in_26ga~9,0.0217" & vbLf
    s = s & "10 in (26 ga)~10in_26ga~10,0.0217" & vbLf
    s = s & "12 in (26 ga)~12in_26ga~12,0.0217" & vbLf
    s = s & "14 in (26 ga)~14in_26ga~14,0.0217" & vbLf
    s = s & "16 in (24 ga)~16in_24ga~16,0.0276" & vbLf
    s = s & "18 in (24 ga)~18in_24ga~18,0.0276" & vbLf
    s = s & "20 in (24 ga)~20in_24ga~20,0.0276" & vbLf
    s = s & "22 in (24 ga)~22in_24ga~22,0.0276" & vbLf
    s = s & "24 in (24 ga)~24in_24ga~24,0.0276" & vbLf
    s = s & "26 in (24 ga)~26in_24ga~26,0.0276" & vbLf
    s = s & "28 in (22 ga)~28in_22ga~28,0.0336" & vbLf
    s = s & "30 in (22 ga)~30in_22ga~30,0.0336" & vbLf
    s = s & "36 in (22 ga)~36in_22ga~36,0.0336" & vbLf
    Cat61 = s
End Function

Private Function Cat62() As String
    Dim s As String
    s = s & "#US_DUCTR|USA (AISC / ASME)|Duct, rectangular|Duct rectangular|SMACNA|Galvanised steel|DUCTR|in|Duct rectangular" & vbLf
    s = s & "8 x 6 in (26 ga)~8x6in_26ga~8,6,0.0217,0.0217" & vbLf
    s = s & "10 x 6 in (26 ga)~10x6in_26ga~10,6,0.0217,0.0217" & vbLf
    s = s & "12 x 6 in (26 ga)~12x6in_26ga~12,6,0.0217,0.0217" & vbLf
    s = s & "12 x 8 in (26 ga)~12x8in_26ga~12,8,0.0217,0.0217" & vbLf
    s = s & "14 x 8 in (24 ga)~14x8in_24ga~14,8,0.0276,0.0276" & vbLf
    s = s & "16 x 8 in (24 ga)~16x8in_24ga~16,8,0.0276,0.0276" & vbLf
    s = s & "16 x 10 in (24 ga)~16x10in_24ga~16,10,0.0276,0.0276" & vbLf
    s = s & "18 x 10 in (24 ga)~18x10in_24ga~18,10,0.0276,0.0276" & vbLf
    s = s & "20 x 10 in (24 ga)~20x10in_24ga~20,10,0.0276,0.0276" & vbLf
    s = s & "20 x 12 in (24 ga)~20x12in_24ga~20,12,0.0276,0.0276" & vbLf
    s = s & "24 x 12 in (24 ga)~24x12in_24ga~24,12,0.0276,0.0276" & vbLf
    s = s & "24 x 16 in (24 ga)~24x16in_24ga~24,16,0.0276,0.0276" & vbLf
    s = s & "30 x 16 in (24 ga)~30x16in_24ga~30,16,0.0276,0.0276" & vbLf
    s = s & "36 x 18 in (22 ga)~36x18in_22ga~36,18,0.0336,0.0336" & vbLf
    s = s & "48 x 24 in (22 ga)~48x24in_22ga~48,24,0.0336,0.0336" & vbLf
    Cat62 = s
End Function

Private Function Cat63() As String
    Dim s As String
    s = s & "#US_DUCTO|USA (AISC / ASME)|Duct, flat oval|Duct flat oval|SMACNA|Galvanised steel|DUCTO|in|Duct flat oval" & vbLf
    s = s & "12 x 6 in (26 ga)~12x6in_26ga~12,6,0.0217" & vbLf
    s = s & "14 x 8 in (24 ga)~14x8in_24ga~14,8,0.0276" & vbLf
    s = s & "18 x 8 in (24 ga)~18x8in_24ga~18,8,0.0276" & vbLf
    s = s & "20 x 10 in (24 ga)~20x10in_24ga~20,10,0.0276" & vbLf
    s = s & "24 x 10 in (24 ga)~24x10in_24ga~24,10,0.0276" & vbLf
    s = s & "26 x 12 in (24 ga)~26x12in_24ga~26,12,0.0276" & vbLf
    s = s & "30 x 12 in (24 ga)~30x12in_24ga~30,12,0.0276" & vbLf
    s = s & "36 x 14 in (22 ga)~36x14in_22ga~36,14,0.0336" & vbLf
    s = s & "40 x 16 in (22 ga)~40x16in_22ga~40,16,0.0336" & vbLf
    Cat63 = s
End Function

Private Function Cat64() As String
    Dim s As String
    s = s & "#US_W|USA (AISC / ASME)|W - wide flange|W|AISC (ASTM A6)|A992|I|in|" & vbLf
    s = s & "W4x13~W4x13~4.16,4.06,0.345,0.28,0.25" & vbLf
    s = s & "W6x9~W6x9~5.9,3.94,0.215,0.17,0.25" & vbLf
    s = s & "W6x15~W6x15~5.99,5.99,0.26,0.23,0.25" & vbLf
    s = s & "W8x10~W8x10~7.89,3.94,0.205,0.17,0.3" & vbLf
    s = s & "W8x18~W8x18~8.14,5.25,0.33,0.23,0.3" & vbLf
    s = s & "W8x31~W8x31~8,8,0.435,0.285,0.394" & vbLf
    s = s & "W10x12~W10x12~9.87,3.96,0.21,0.19,0.3" & vbLf
    s = s & "W10x22~W10x22~10.2,5.75,0.36,0.24,0.3" & vbLf
    s = s & "W10x33~W10x33~9.73,7.96,0.435,0.29,0.5" & vbLf
    s = s & "W12x14~W12x14~11.9,3.97,0.225,0.2,0.3" & vbLf
    s = s & "W12x26~W12x26~12.2,6.49,0.38,0.23,0.3" & vbLf
    s = s & "W12x50~W12x50~12.2,8.08,0.64,0.37,0.5" & vbLf
    s = s & "W14x22~W14x22~13.7,5,0.335,0.23,0.4" & vbLf
    s = s & "W14x30~W14x30~13.8,6.73,0.385,0.27,0.4" & vbLf
    s = s & "W16x26~W16x26~15.7,5.5,0.345,0.25,0.4" & vbLf
    s = s & "W16x40~W16x40~16,7,0.505,0.305,0.4" & vbLf
    s = s & "W18x35~W18x35~17.7,6,0.425,0.3,0.4" & vbLf
    s = s & "W18x50~W18x50~18,7.5,0.57,0.355,0.4" & vbLf
    s = s & "W21x44~W21x44~20.7,6.5,0.45,0.35,0.5" & vbLf
    s = s & "W24x55~W24x55~23.6,7.01,0.505,0.395,0.5" & vbLf
    Cat64 = s
End Function

Private Function Cat65() As String
    Dim s As String
    s = s & "#US_HSSRECT|USA (AISC / ASME)|HSS rectangular|HSS rectangular|ASTM A500|A500 Gr C|RHS|in|" & vbLf
    s = s & "HSS2x1x1/8~HSS2x1x0.125~1,2,0.125,0.25,0.125" & vbLf
    s = s & "HSS2x1x3/16~HSS2x1x0.1875~1,2,0.1875,0.375,0.1875" & vbLf
    s = s & "HSS3x2x1/8~HSS3x2x0.125~2,3,0.125,0.25,0.125" & vbLf
    s = s & "HSS3x2x3/16~HSS3x2x0.1875~2,3,0.1875,0.375,0.1875" & vbLf
    s = s & "HSS3x2x1/4~HSS3x2x0.25~2,3,0.25,0.5,0.25" & vbLf
    s = s & "HSS4x2x1/8~HSS4x2x0.125~2,4,0.125,0.25,0.125" & vbLf
    s = s & "HSS4x2x3/16~HSS4x2x0.1875~2,4,0.1875,0.375,0.1875" & vbLf
    s = s & "HSS4x2x1/4~HSS4x2x0.25~2,4,0.25,0.5,0.25" & vbLf
    s = s & "HSS4x2x5/16~HSS4x2x0.3125~2,4,0.3125,0.625,0.3125" & vbLf
    s = s & "HSS4x3x1/8~HSS4x3x0.125~3,4,0.125,0.25,0.125" & vbLf
    s = s & "HSS4x3x3/16~HSS4x3x0.1875~3,4,0.1875,0.375,0.1875" & vbLf
    s = s & "HSS4x3x1/4~HSS4x3x0.25~3,4,0.25,0.5,0.25" & vbLf
    s = s & "HSS4x3x5/16~HSS4x3x0.3125~3,4,0.3125,0.625,0.3125" & vbLf
    s = s & "HSS5x3x3/16~HSS5x3x0.1875~3,5,0.1875,0.375,0.1875" & vbLf
    s = s & "HSS5x3x1/4~HSS5x3x0.25~3,5,0.25,0.5,0.25" & vbLf
    s = s & "HSS5x3x5/16~HSS5x3x0.3125~3,5,0.3125,0.625,0.3125" & vbLf
    s = s & "HSS5x3x3/8~HSS5x3x0.375~3,5,0.375,0.75,0.375" & vbLf
    s = s & "HSS6x2x3/16~HSS6x2x0.1875~2,6,0.1875,0.375,0.1875" & vbLf
    s = s & "HSS6x2x1/4~HSS6x2x0.25~2,6,0.25,0.5,0.25" & vbLf
    s = s & "HSS6x2x5/16~HSS6x2x0.3125~2,6,0.3125,0.625,0.3125" & vbLf
    s = s & "HSS6x2x3/8~HSS6x2x0.375~2,6,0.375,0.75,0.375" & vbLf
    s = s & "HSS6x3x3/16~HSS6x3x0.1875~3,6,0.1875,0.375,0.1875" & vbLf
    s = s & "HSS6x3x1/4~HSS6x3x0.25~3,6,0.25,0.5,0.25" & vbLf
    s = s & "HSS6x3x5/16~HSS6x3x0.3125~3,6,0.3125,0.625,0.3125" & vbLf
    s = s & "HSS6x3x3/8~HSS6x3x0.375~3,6,0.375,0.75,0.375" & vbLf
    s = s & "HSS6x4x3/16~HSS6x4x0.1875~4,6,0.1875,0.375,0.1875" & vbLf
    s = s & "HSS6x4x1/4~HSS6x4x0.25~4,6,0.25,0.5,0.25" & vbLf
    s = s & "HSS6x4x5/16~HSS6x4x0.3125~4,6,0.3125,0.625,0.3125" & vbLf
    s = s & "HSS6x4x3/8~HSS6x4x0.375~4,6,0.375,0.75,0.375" & vbLf
    s = s & "HSS6x4x1/2~HSS6x4x0.5~4,6,0.5,1,0.5" & vbLf
    s = s & "HSS8x4x3/16~HSS8x4x0.1875~4,8,0.1875,0.375,0.1875" & vbLf
    s = s & "HSS8x4x1/4~HSS8x4x0.25~4,8,0.25,0.5,0.25" & vbLf
    s = s & "HSS8x4x5/16~HSS8x4x0.3125~4,8,0.3125,0.625,0.3125" & vbLf
    s = s & "HSS8x4x3/8~HSS8x4x0.375~4,8,0.375,0.75,0.375" & vbLf
    s = s & "HSS8x4x1/2~HSS8x4x0.5~4,8,0.5,1,0.5" & vbLf
    s = s & "HSS8x6x1/4~HSS8x6x0.25~6,8,0.25,0.5,0.25" & vbLf
    s = s & "HSS8x6x5/16~HSS8x6x0.3125~6,8,0.3125,0.625,0.3125" & vbLf
    s = s & "HSS8x6x3/8~HSS8x6x0.375~6,8,0.375,0.75,0.375" & vbLf
    s = s & "HSS8x6x1/2~HSS8x6x0.5~6,8,0.5,1,0.5" & vbLf
    s = s & "HSS10x5x1/4~HSS10x5x0.25~5,10,0.25,0.5,0.25" & vbLf
    s = s & "HSS10x5x5/16~HSS10x5x0.3125~5,10,0.3125,0.625,0.3125" & vbLf
    s = s & "HSS10x5x3/8~HSS10x5x0.375~5,10,0.375,0.75,0.375" & vbLf
    s = s & "HSS10x5x1/2~HSS10x5x0.5~5,10,0.5,1,0.5" & vbLf
    s = s & "HSS10x6x1/4~HSS10x6x0.25~6,10,0.25,0.5,0.25" & vbLf
    s = s & "HSS10x6x3/8~HSS10x6x0.375~6,10,0.375,0.75,0.375" & vbLf
    s = s & "HSS10x6x1/2~HSS10x6x0.5~6,10,0.5,1,0.5" & vbLf
    s = s & "HSS12x6x1/4~HSS12x6x0.25~6,12,0.25,0.5,0.25" & vbLf
    s = s & "HSS12x6x3/8~HSS12x6x0.375~6,12,0.375,0.75,0.375" & vbLf
    s = s & "HSS12x6x1/2~HSS12x6x0.5~6,12,0.5,1,0.5" & vbLf
    s = s & "HSS12x8x1/4~HSS12x8x0.25~8,12,0.25,0.5,0.25" & vbLf
    s = s & "HSS12x8x3/8~HSS12x8x0.375~8,12,0.375,0.75,0.375" & vbLf
    s = s & "HSS12x8x1/2~HSS12x8x0.5~8,12,0.5,1,0.5" & vbLf
    Cat65 = s
End Function

Private Function Cat66() As String
    Dim s As String
    s = s & "#US_WT|USA (AISC / ASME)|WT - tee cut from W|WT|AISC (ASTM A6)|A992|T|in|WT" & vbLf
    s = s & "WT2x6.5 (from W4x13)~WT2x6.5~2.08,4.06,0.345,0.28,0.25" & vbLf
    s = s & "WT3x4.5 (from W6x9)~WT3x4.5~2.95,3.94,0.215,0.17,0.25" & vbLf
    s = s & "WT3x7.5 (from W6x15)~WT3x7.5~2.995,5.99,0.26,0.23,0.25" & vbLf
    s = s & "WT4x5 (from W8x10)~WT4x5~3.945,3.94,0.205,0.17,0.3" & vbLf
    s = s & "WT4x9 (from W8x18)~WT4x9~4.07,5.25,0.33,0.23,0.3" & vbLf
    s = s & "WT4x15.5 (from W8x31)~WT4x15.5~4,8,0.435,0.285,0.394" & vbLf
    s = s & "WT5x6 (from W10x12)~WT5x6~4.935,3.96,0.21,0.19,0.3" & vbLf
    s = s & "WT5x11 (from W10x22)~WT5x11~5.1,5.75,0.36,0.24,0.3" & vbLf
    s = s & "WT5x16.5 (from W10x33)~WT5x16.5~4.865,7.96,0.435,0.29,0.5" & vbLf
    s = s & "WT6x7 (from W12x14)~WT6x7~5.95,3.97,0.225,0.2,0.3" & vbLf
    s = s & "WT6x13 (from W12x26)~WT6x13~6.1,6.49,0.38,0.23,0.3" & vbLf
    s = s & "WT6x25 (from W12x50)~WT6x25~6.1,8.08,0.64,0.37,0.5" & vbLf
    s = s & "WT7x11 (from W14x22)~WT7x11~6.85,5,0.335,0.23,0.4" & vbLf
    s = s & "WT7x15 (from W14x30)~WT7x15~6.9,6.73,0.385,0.27,0.4" & vbLf
    s = s & "WT8x13 (from W16x26)~WT8x13~7.85,5.5,0.345,0.25,0.4" & vbLf
    s = s & "WT8x20 (from W16x40)~WT8x20~8,7,0.505,0.305,0.4" & vbLf
    s = s & "WT9x17.5 (from W18x35)~WT9x17.5~8.85,6,0.425,0.3,0.4" & vbLf
    s = s & "WT9x25 (from W18x50)~WT9x25~9,7.5,0.57,0.355,0.4" & vbLf
    s = s & "WT10.5x22 (from W21x44)~WT10.5x22~10.35,6.5,0.45,0.35,0.5" & vbLf
    s = s & "WT12x27.5 (from W24x55)~WT12x27.5~11.8,7.01,0.505,0.395,0.5" & vbLf
    Cat66 = s
End Function

Private Function Cat67() As String
    Dim s As String
    s = s & "#US_C|USA (AISC / ASME)|C - channel, tapered flanges|C|AISC (ASTM A6)|A36|C|in|" & vbLf
    s = s & "C3x4.1~C3x4.1~3,1.41,0.273,0.17,0.205,0.102,16.67" & vbLf
    s = s & "C3x6~C3x6~3,1.6,0.273,0.356,0.205,0.102,16.67" & vbLf
    s = s & "C4x5.4~C4x5.4~4,1.58,0.296,0.184,0.222,0.111,16.67" & vbLf
    s = s & "C4x7.25~C4x7.25~4,1.72,0.296,0.321,0.222,0.111,16.67" & vbLf
    s = s & "C5x6.7~C5x6.7~5,1.75,0.32,0.19,0.24,0.12,16.67" & vbLf
    s = s & "C6x8.2~C6x8.2~6,1.92,0.343,0.2,0.257,0.129,16.67" & vbLf
    s = s & "C6x10.5~C6x10.5~6,2.03,0.343,0.314,0.257,0.129,16.67" & vbLf
    s = s & "C8x11.5~C8x11.5~8,2.26,0.39,0.22,0.292,0.146,16.67" & vbLf
    s = s & "C8x13.75~C8x13.75~8,2.34,0.39,0.303,0.292,0.146,16.67" & vbLf
    s = s & "C10x15.3~C10x15.3~10,2.6,0.436,0.24,0.327,0.164,16.67" & vbLf
    s = s & "C10x20~C10x20~10,2.74,0.436,0.379,0.327,0.164,16.67" & vbLf
    s = s & "C12x20.7~C12x20.7~12,2.94,0.501,0.282,0.376,0.188,16.67" & vbLf
    s = s & "C12x25~C12x25~12,3.05,0.501,0.387,0.376,0.188,16.67" & vbLf
    s = s & "C15x33.9~C15x33.9~15,3.4,0.65,0.4,0.488,0.244,16.67" & vbLf
    Cat67 = s
End Function

Private Function Cat68() As String
    Dim s As String
    s = s & "#US_LEQ|USA (AISC / ASME)|L - equal angle|L equal|AISC (ASTM A6)|A36|L|in|" & vbLf
    s = s & "L1x1x1/8~L1x1x0.125~1,1,0.125,0.25,0.1" & vbLf
    s = s & "L1x1x1/4~L1x1x0.25~1,1,0.25,0.25,0.125" & vbLf
    s = s & "L1-1/4x1-1/4x1/8~L1.25x1.25x0.125~1.25,1.25,0.125,0.25,0.1" & vbLf
    s = s & "L1-1/2x1-1/2x1/8~L1.5x1.5x0.125~1.5,1.5,0.125,0.25,0.1" & vbLf
    s = s & "L1-1/2x1-1/2x3/16~L1.5x1.5x0.1875~1.5,1.5,0.1875,0.25,0.125" & vbLf
    s = s & "L1-1/2x1-1/2x1/4~L1.5x1.5x0.25~1.5,1.5,0.25,0.25,0.125" & vbLf
    s = s & "L2x2x1/8~L2x2x0.125~2,2,0.125,0.25,0.1" & vbLf
    s = s & "L2x2x3/16~L2x2x0.1875~2,2,0.1875,0.25,0.125" & vbLf
    s = s & "L2x2x1/4~L2x2x0.25~2,2,0.25,0.25,0.125" & vbLf
    s = s & "L2x2x3/8~L2x2x0.375~2,2,0.375,0.25,0.125" & vbLf
    s = s & "L2-1/2x2-1/2x3/16~L2.5x2.5x0.1875~2.5,2.5,0.1875,0.25,0.125" & vbLf
    s = s & "L2-1/2x2-1/2x1/4~L2.5x2.5x0.25~2.5,2.5,0.25,0.25,0.125" & vbLf
    s = s & "L2-1/2x2-1/2x3/8~L2.5x2.5x0.375~2.5,2.5,0.375,0.25,0.125" & vbLf
    s = s & "L3x3x3/16~L3x3x0.1875~3,3,0.1875,0.375,0.15" & vbLf
    s = s & "L3x3x1/4~L3x3x0.25~3,3,0.25,0.375,0.1875" & vbLf
    s = s & "L3x3x5/16~L3x3x0.3125~3,3,0.3125,0.375,0.1875" & vbLf
    s = s & "L3x3x3/8~L3x3x0.375~3,3,0.375,0.375,0.1875" & vbLf
    s = s & "L3x3x1/2~L3x3x0.5~3,3,0.5,0.375,0.1875" & vbLf
    s = s & "L4x4x1/4~L4x4x0.25~4,4,0.25,0.375,0.1875" & vbLf
    s = s & "L4x4x5/16~L4x4x0.3125~4,4,0.3125,0.375,0.1875" & vbLf
    s = s & "L4x4x3/8~L4x4x0.375~4,4,0.375,0.375,0.1875" & vbLf
    s = s & "L4x4x1/2~L4x4x0.5~4,4,0.5,0.375,0.1875" & vbLf
    s = s & "L5x5x3/8~L5x5x0.375~5,5,0.375,0.5,0.25" & vbLf
    s = s & "L5x5x1/2~L5x5x0.5~5,5,0.5,0.5,0.25" & vbLf
    s = s & "L6x6x3/8~L6x6x0.375~6,6,0.375,0.5,0.25" & vbLf
    s = s & "L6x6x1/2~L6x6x0.5~6,6,0.5,0.5,0.25" & vbLf
    s = s & "L6x6x5/8~L6x6x0.625~6,6,0.625,0.5,0.25" & vbLf
    s = s & "L8x8x1/2~L8x8x0.5~8,8,0.5,0.625,0.3125" & vbLf
    s = s & "L8x8x3/4~L8x8x0.75~8,8,0.75,0.625,0.3125" & vbLf
    s = s & "L8x8x1~L8x8x1~8,8,1,0.625,0.3125" & vbLf
    Cat68 = s
End Function

Private Function Cat69() As String
    Dim s As String
    s = s & "#US_LUN|USA (AISC / ASME)|L - unequal angle|L unequal|AISC (ASTM A6)|A36|L|in|" & vbLf
    s = s & "L3x2x3/16~L3x2x0.1875~3,2,0.1875,0.375,0.15" & vbLf
    s = s & "L3x2x1/4~L3x2x0.25~3,2,0.25,0.375,0.1875" & vbLf
    s = s & "L3x2x3/8~L3x2x0.375~3,2,0.375,0.375,0.1875" & vbLf
    s = s & "L4x3x1/4~L4x3x0.25~4,3,0.25,0.375,0.1875" & vbLf
    s = s & "L4x3x3/8~L4x3x0.375~4,3,0.375,0.375,0.1875" & vbLf
    s = s & "L4x3x1/2~L4x3x0.5~4,3,0.5,0.375,0.1875" & vbLf
    s = s & "L5x3x1/4~L5x3x0.25~5,3,0.25,0.5,0.2" & vbLf
    s = s & "L5x3x3/8~L5x3x0.375~5,3,0.375,0.5,0.25" & vbLf
    s = s & "L5x3x1/2~L5x3x0.5~5,3,0.5,0.5,0.25" & vbLf
    s = s & "L6x4x3/8~L6x4x0.375~6,4,0.375,0.5,0.25" & vbLf
    s = s & "L6x4x1/2~L6x4x0.5~6,4,0.5,0.5,0.25" & vbLf
    s = s & "L8x4x1/2~L8x4x0.5~8,4,0.5,0.625,0.3125" & vbLf
    s = s & "L8x4x3/4~L8x4x0.75~8,4,0.75,0.625,0.3125" & vbLf
    Cat69 = s
End Function

Private Function Cat70() As String
    Dim s As String
    s = s & "#US_STRUT|USA (AISC / ASME)|Strut channel|Strut|Unistrut type|Pre-galvanized|STRUT|in|Strut" & vbLf
    s = s & "P1000  1-5/8 x 1-5/8 x 12 ga~P1000~1.625,1.625,0.105,0.875,0.36,0.04" & vbLf
    s = s & "P3300  1-5/8 x 7/8 x 12 ga~P3300~1.625,0.875,0.105,0.875,0.28,0.04" & vbLf
    s = s & "P1100  1-5/8 x 1-5/8 x 14 ga~P1100~1.625,1.625,0.075,0.875,0.36,0.04" & vbLf
    s = s & "P4000  1-5/8 x 13/16 x 16 ga~P4000~1.625,0.8125,0.0598,0.875,0.28,0.04" & vbLf
    Cat70 = s
End Function

Private Function Cat71() As String
    Dim s As String
    s = s & "#US_STRUT2|USA (AISC / ASME)|Strut channel, back-to-back|Strut back-to-back|Unistrut type|Pre-galvanized|STRUT2|in|Strut back-to-back" & vbLf
    s = s & "P1001  1-5/8 x 3-1/4 x 12 ga~P1001~1.625,1.625,0.105,0.875,0.36,0.04" & vbLf
    s = s & "P3301  1-5/8 x 1-3/4 x 12 ga~P3301~1.625,0.875,0.105,0.875,0.28,0.04" & vbLf
    Cat71 = s
End Function

Private Function Cat72() As String
    Dim s As String
    s = s & "#US_FLAT|USA (AISC / ASME)|Flat bar|Flat bar|ASTM A36|A36|FLAT|in|Flat bar" & vbLf
    s = s & "1 x 1/8~1x0.125~1,0.125" & vbLf
    s = s & "1 x 1/4~1x0.25~1,0.25" & vbLf
    s = s & "1-1/2 x 1/4~1.5x0.25~1.5,0.25" & vbLf
    s = s & "2 x 1/4~2x0.25~2,0.25" & vbLf
    s = s & "2 x 3/8~2x0.375~2,0.375" & vbLf
    s = s & "2 x 1/2~2x0.5~2,0.5" & vbLf
    s = s & "3 x 1/4~3x0.25~3,0.25" & vbLf
    s = s & "3 x 3/8~3x0.375~3,0.375" & vbLf
    s = s & "3 x 1/2~3x0.5~3,0.5" & vbLf
    s = s & "4 x 1/4~4x0.25~4,0.25" & vbLf
    s = s & "4 x 3/8~4x0.375~4,0.375" & vbLf
    s = s & "4 x 1/2~4x0.5~4,0.5" & vbLf
    s = s & "6 x 1/4~6x0.25~6,0.25" & vbLf
    s = s & "6 x 3/8~6x0.375~6,0.375" & vbLf
    s = s & "6 x 1/2~6x0.5~6,0.5" & vbLf
    Cat72 = s
End Function

Private Function Cat73() As String
    Dim s As String
    s = s & "#US_RBAR|USA (AISC / ASME)|Round bar|Round bar|ASTM A36|A36|RBAR|in|Round bar" & vbLf
    s = s & "1/4 in~0.25~0.25" & vbLf
    s = s & "3/8 in~0.375~0.375" & vbLf
    s = s & "1/2 in~0.5~0.5" & vbLf
    s = s & "5/8 in~0.625~0.625" & vbLf
    s = s & "3/4 in~0.75~0.75" & vbLf
    s = s & "1 in~1~1" & vbLf
    s = s & "1-1/4 in~1.25~1.25" & vbLf
    s = s & "1-1/2 in~1.5~1.5" & vbLf
    s = s & "2 in~2~2" & vbLf
    s = s & "2-1/2 in~2.5~2.5" & vbLf
    s = s & "3 in~3~3" & vbLf
    s = s & "4 in~4~4" & vbLf
    Cat73 = s
End Function

Private Function Cat74() As String
    Dim s As String
    s = s & "#US_SBAR|USA (AISC / ASME)|Square bar|Square bar|ASTM A36|A36|SBAR|in|Square bar" & vbLf
    s = s & "3/8 in~0.375~0.375" & vbLf
    s = s & "1/2 in~0.5~0.5" & vbLf
    s = s & "5/8 in~0.625~0.625" & vbLf
    s = s & "3/4 in~0.75~0.75" & vbLf
    s = s & "1 in~1~1" & vbLf
    s = s & "1-1/4 in~1.25~1.25" & vbLf
    s = s & "1-1/2 in~1.5~1.5" & vbLf
    s = s & "2 in~2~2" & vbLf
    Cat74 = s
End Function

Private Function Cat75() As String
    Dim s As String
    s = s & "#US_LUMBER|USA (AISC / ASME)|Lumber, dimensional (dressed)|Lumber|PS 20|SPF No.2|TIMBER|in|Lumber" & vbLf
    s = s & "1x2~1x2~0.75,1.5,0.0625" & vbLf
    s = s & "1x3~1x3~0.75,2.5,0.0625" & vbLf
    s = s & "1x4~1x4~0.75,3.5,0.0625" & vbLf
    s = s & "1x6~1x6~0.75,5.5,0.0625" & vbLf
    s = s & "1x8~1x8~0.75,7.25,0.0625" & vbLf
    s = s & "1x10~1x10~0.75,9.25,0.0625" & vbLf
    s = s & "1x12~1x12~0.75,11.25,0.0625" & vbLf
    s = s & "2x2~2x2~1.5,1.5,0.125" & vbLf
    s = s & "2x3~2x3~1.5,2.5,0.125" & vbLf
    s = s & "2x4~2x4~1.5,3.5,0.125" & vbLf
    s = s & "2x6~2x6~1.5,5.5,0.125" & vbLf
    s = s & "2x8~2x8~1.5,7.25,0.125" & vbLf
    s = s & "2x10~2x10~1.5,9.25,0.125" & vbLf
    s = s & "2x12~2x12~1.5,11.25,0.125" & vbLf
    s = s & "4x4~4x4~3.5,3.5,0.125" & vbLf
    s = s & "4x6~4x6~3.5,5.5,0.125" & vbLf
    s = s & "4x8~4x8~3.5,7.25,0.125" & vbLf
    s = s & "6x6~6x6~5.5,5.5,0.125" & vbLf
    s = s & "6x8~6x8~5.5,7.25,0.125" & vbLf
    Cat75 = s
End Function

Private Function Cat76() As String
    Dim s As String
    s = s & "#US_LVL|USA (AISC / ASME)|LVL beam|LVL|ASTM D5456|2.0E|TIMBER|in|LVL" & vbLf
    s = s & "1-3/4 x 9-1/4~1-3-4x9-1-4~1.75,9.25,0" & vbLf
    s = s & "1-3/4 x 9-1/2~1-3-4x9-1-2~1.75,9.5,0" & vbLf
    s = s & "1-3/4 x 11-1/4~1-3-4x11-1-4~1.75,11.25,0" & vbLf
    s = s & "1-3/4 x 11-7/8~1-3-4x11-7-8~1.75,11.875,0" & vbLf
    s = s & "1-3/4 x 14~1-3-4x14~1.75,14,0" & vbLf
    s = s & "1-3/4 x 16~1-3-4x16~1.75,16,0" & vbLf
    s = s & "1-3/4 x 18~1-3-4x18~1.75,18,0" & vbLf
    s = s & "1-3/4 x 24~1-3-4x24~1.75,24,0" & vbLf
    Cat76 = s
End Function

Private Function Cat77() As String
    Dim s As String
    s = s & "#US_GLULAM|USA (AISC / ASME)|Glulam beam|Glulam|ANSI A190.1|24F-V4|TIMBER|in|Glulam" & vbLf
    s = s & "3-1/8 x 6~3-1-8x6~3.125,6,0" & vbLf
    s = s & "3-1/8 x 7-1/2~3-1-8x7-1-2~3.125,7.5,0" & vbLf
    s = s & "3-1/8 x 9~3-1-8x9~3.125,9,0" & vbLf
    s = s & "3-1/8 x 10-1/2~3-1-8x10-1-2~3.125,10.5,0" & vbLf
    s = s & "3-1/8 x 12~3-1-8x12~3.125,12,0" & vbLf
    s = s & "5-1/8 x 9~5-1-8x9~5.125,9,0" & vbLf
    s = s & "5-1/8 x 12~5-1-8x12~5.125,12,0" & vbLf
    s = s & "5-1/8 x 13-1/2~5-1-8x13-1-2~5.125,13.5,0" & vbLf
    s = s & "5-1/8 x 15~5-1-8x15~5.125,15,0" & vbLf
    s = s & "5-1/8 x 18~5-1-8x18~5.125,18,0" & vbLf
    s = s & "6-3/4 x 15~6-3-4x15~6.75,15,0" & vbLf
    s = s & "6-3/4 x 18~6-3-4x18~6.75,18,0" & vbLf
    s = s & "6-3/4 x 24~6-3-4x24~6.75,24,0" & vbLf
    Cat77 = s
End Function

Private Function Cat78() As String
    Dim s As String
    s = s & "#US_IJOIST|USA (AISC / ASME)|I-joist|I-joist|ASTM D5055|Typical|I|in|I-joist" & vbLf
    s = s & "I-joist 110 series  9-1/2~IJ110_9.5~9.5,1.75,1.375,0.375,0" & vbLf
    s = s & "I-joist 110 series  11-7/8~IJ110_11.875~11.875,1.75,1.375,0.375,0" & vbLf
    s = s & "I-joist 110 series  14~IJ110_14~14,1.75,1.375,0.375,0" & vbLf
    s = s & "I-joist 210 series  9-1/2~IJ210_9.5~9.5,2.0625,1.375,0.375,0" & vbLf
    s = s & "I-joist 210 series  11-7/8~IJ210_11.875~11.875,2.0625,1.375,0.375,0" & vbLf
    s = s & "I-joist 210 series  14~IJ210_14~14,2.0625,1.375,0.375,0" & vbLf
    s = s & "I-joist 210 series  16~IJ210_16~16,2.0625,1.375,0.375,0" & vbLf
    s = s & "I-joist 230 series  9-1/2~IJ230_9.5~9.5,2.3125,1.375,0.375,0" & vbLf
    s = s & "I-joist 230 series  11-7/8~IJ230_11.875~11.875,2.3125,1.375,0.375,0" & vbLf
    s = s & "I-joist 230 series  14~IJ230_14~14,2.3125,1.375,0.375,0" & vbLf
    s = s & "I-joist 230 series  16~IJ230_16~16,2.3125,1.375,0.375,0" & vbLf
    s = s & "I-joist 360 series  9-1/2~IJ360_9.5~9.5,2.3125,1.5,0.375,0" & vbLf
    s = s & "I-joist 360 series  11-7/8~IJ360_11.875~11.875,2.3125,1.5,0.375,0" & vbLf
    s = s & "I-joist 360 series  14~IJ360_14~14,2.3125,1.5,0.375,0" & vbLf
    s = s & "I-joist 360 series  16~IJ360_16~16,2.3125,1.5,0.375,0" & vbLf
    s = s & "I-joist 560 series  9-1/2~IJ560_9.5~9.5,3.5,1.5,0.375,0" & vbLf
    s = s & "I-joist 560 series  11-7/8~IJ560_11.875~11.875,3.5,1.5,0.375,0" & vbLf
    s = s & "I-joist 560 series  14~IJ560_14~14,3.5,1.5,0.375,0" & vbLf
    s = s & "I-joist 560 series  16~IJ560_16~16,3.5,1.5,0.375,0" & vbLf
    Cat78 = s
End Function

Private Function Cat79() As String
    Dim s As String
    s = s & "#US_HSSSQ|USA (AISC / ASME)|HSS square|HSS square|ASTM A500|A500 Gr C|RHS|in|" & vbLf
    s = s & "HSS1-1/2x1-1/2x1/8~HSS1.5x1.5x0.125~1.5,1.5,0.125,0.25,0.125" & vbLf
    s = s & "HSS1-1/2x1-1/2x3/16~HSS1.5x1.5x0.1875~1.5,1.5,0.1875,0.375,0.1875" & vbLf
    s = s & "HSS2x2x1/8~HSS2x2x0.125~2,2,0.125,0.25,0.125" & vbLf
    s = s & "HSS2x2x3/16~HSS2x2x0.1875~2,2,0.1875,0.375,0.1875" & vbLf
    s = s & "HSS2x2x1/4~HSS2x2x0.25~2,2,0.25,0.5,0.25" & vbLf
    s = s & "HSS2-1/2x2-1/2x1/8~HSS2.5x2.5x0.125~2.5,2.5,0.125,0.25,0.125" & vbLf
    s = s & "HSS2-1/2x2-1/2x3/16~HSS2.5x2.5x0.1875~2.5,2.5,0.1875,0.375,0.1875" & vbLf
    s = s & "HSS2-1/2x2-1/2x1/4~HSS2.5x2.5x0.25~2.5,2.5,0.25,0.5,0.25" & vbLf
    s = s & "HSS3x3x1/8~HSS3x3x0.125~3,3,0.125,0.25,0.125" & vbLf
    s = s & "HSS3x3x3/16~HSS3x3x0.1875~3,3,0.1875,0.375,0.1875" & vbLf
    s = s & "HSS3x3x1/4~HSS3x3x0.25~3,3,0.25,0.5,0.25" & vbLf
    s = s & "HSS3x3x5/16~HSS3x3x0.3125~3,3,0.3125,0.625,0.3125" & vbLf
    s = s & "HSS3-1/2x3-1/2x3/16~HSS3.5x3.5x0.1875~3.5,3.5,0.1875,0.375,0.1875" & vbLf
    s = s & "HSS3-1/2x3-1/2x1/4~HSS3.5x3.5x0.25~3.5,3.5,0.25,0.5,0.25" & vbLf
    s = s & "HSS4x4x1/8~HSS4x4x0.125~4,4,0.125,0.25,0.125" & vbLf
    s = s & "HSS4x4x3/16~HSS4x4x0.1875~4,4,0.1875,0.375,0.1875" & vbLf
    s = s & "HSS4x4x1/4~HSS4x4x0.25~4,4,0.25,0.5,0.25" & vbLf
    s = s & "HSS4x4x5/16~HSS4x4x0.3125~4,4,0.3125,0.625,0.3125" & vbLf
    s = s & "HSS4x4x3/8~HSS4x4x0.375~4,4,0.375,0.75,0.375" & vbLf
    s = s & "HSS4x4x1/2~HSS4x4x0.5~4,4,0.5,1,0.5" & vbLf
    s = s & "HSS5x5x3/16~HSS5x5x0.1875~5,5,0.1875,0.375,0.1875" & vbLf
    s = s & "HSS5x5x1/4~HSS5x5x0.25~5,5,0.25,0.5,0.25" & vbLf
    s = s & "HSS5x5x5/16~HSS5x5x0.3125~5,5,0.3125,0.625,0.3125" & vbLf
    s = s & "HSS5x5x3/8~HSS5x5x0.375~5,5,0.375,0.75,0.375" & vbLf
    s = s & "HSS5x5x1/2~HSS5x5x0.5~5,5,0.5,1,0.5" & vbLf
    s = s & "HSS6x6x3/16~HSS6x6x0.1875~6,6,0.1875,0.375,0.1875" & vbLf
    s = s & "HSS6x6x1/4~HSS6x6x0.25~6,6,0.25,0.5,0.25" & vbLf
    s = s & "HSS6x6x5/16~HSS6x6x0.3125~6,6,0.3125,0.625,0.3125" & vbLf
    s = s & "HSS6x6x3/8~HSS6x6x0.375~6,6,0.375,0.75,0.375" & vbLf
    s = s & "HSS6x6x1/2~HSS6x6x0.5~6,6,0.5,1,0.5" & vbLf
    s = s & "HSS8x8x1/4~HSS8x8x0.25~8,8,0.25,0.5,0.25" & vbLf
    s = s & "HSS8x8x5/16~HSS8x8x0.3125~8,8,0.3125,0.625,0.3125" & vbLf
    s = s & "HSS8x8x3/8~HSS8x8x0.375~8,8,0.375,0.75,0.375" & vbLf
    s = s & "HSS8x8x1/2~HSS8x8x0.5~8,8,0.5,1,0.5" & vbLf
    s = s & "HSS8x8x5/8~HSS8x8x0.625~8,8,0.625,1.25,0.625" & vbLf
    s = s & "HSS10x10x1/4~HSS10x10x0.25~10,10,0.25,0.5,0.25" & vbLf
    s = s & "HSS10x10x3/8~HSS10x10x0.375~10,10,0.375,0.75,0.375" & vbLf
    s = s & "HSS10x10x1/2~HSS10x10x0.5~10,10,0.5,1,0.5" & vbLf
    s = s & "HSS10x10x5/8~HSS10x10x0.625~10,10,0.625,1.25,0.625" & vbLf
    s = s & "HSS12x12x1/4~HSS12x12x0.25~12,12,0.25,0.5,0.25" & vbLf
    s = s & "HSS12x12x3/8~HSS12x12x0.375~12,12,0.375,0.75,0.375" & vbLf
    s = s & "HSS12x12x1/2~HSS12x12x0.5~12,12,0.5,1,0.5" & vbLf
    s = s & "HSS12x12x5/8~HSS12x12x0.625~12,12,0.625,1.25,0.625" & vbLf
    Cat79 = s
End Function

Private Function Cat80() As String
    Dim s As String
    s = s & "#US_HSSRND|USA (AISC / ASME)|HSS round|HSS round|ASTM A500|A500 Gr C|CHS|in|" & vbLf
    s = s & "HSS1.660x0.140~HSS1.660x0.140~1.66,0.14" & vbLf
    s = s & "HSS1.900x0.145~HSS1.900x0.145~1.9,0.145" & vbLf
    s = s & "HSS2.375x0.154~HSS2.375x0.154~2.375,0.154" & vbLf
    s = s & "HSS2.875x0.203~HSS2.875x0.203~2.875,0.203" & vbLf
    s = s & "HSS3.500x0.216~HSS3.500x0.216~3.5,0.216" & vbLf
    s = s & "HSS4.000x0.226~HSS4.000x0.226~4,0.226" & vbLf
    s = s & "HSS4.500x0.237~HSS4.500x0.237~4.5,0.237" & vbLf
    s = s & "HSS5.563x0.258~HSS5.563x0.258~5.563,0.258" & vbLf
    s = s & "HSS6.625x0.280~HSS6.625x0.280~6.625,0.28" & vbLf
    s = s & "HSS8.625x0.322~HSS8.625x0.322~8.625,0.322" & vbLf
    s = s & "HSS10.750x0.365~HSS10.750x0.365~10.75,0.365" & vbLf
    s = s & "HSS12.750x0.375~HSS12.750x0.375~12.75,0.375" & vbLf
    Cat80 = s
End Function

Private Function Cat81() As String
    Dim s As String
    s = s & "#AL_CHS|Aluminium (AS/NZS 1866 / EN 755)|Round tube|Round tube|AS/NZS 1866|6060-T5|CHS|mm|Round tube" & vbLf
    s = s & "19.05 x 1.6~19.05x1.6~19.05,1.6" & vbLf
    s = s & "25.4 x 1.6~25.4x1.6~25.4,1.6" & vbLf
    s = s & "31.75 x 1.6~31.75x1.6~31.75,1.6" & vbLf
    s = s & "38.1 x 1.6~38.1x1.6~38.1,1.6" & vbLf
    s = s & "50.8 x 1.6~50.8x1.6~50.8,1.6" & vbLf
    s = s & "50.8 x 3.0~50.8x3.0~50.8,3" & vbLf
    s = s & "76.2 x 3.0~76.2x3.0~76.2,3" & vbLf
    Cat81 = s
End Function

Private Function Cat82() As String
    Dim s As String
    s = s & "#AL_SHS|Aluminium (AS/NZS 1866 / EN 755)|Square tube|Square tube|AS/NZS 1866|6060-T5|RHS|mm|Square tube" & vbLf
    s = s & "20 x 20 x 1.6~20x20x1.6~20,20,1.6,1,0.5" & vbLf
    s = s & "25 x 25 x 1.6~25x25x1.6~25,25,1.6,1,0.5" & vbLf
    s = s & "25 x 25 x 3.0~25x25x3.0~25,25,3,1,0.5" & vbLf
    s = s & "32 x 32 x 1.6~32x32x1.6~32,32,1.6,1,0.5" & vbLf
    s = s & "38 x 38 x 1.6~38x38x1.6~38,38,1.6,1,0.5" & vbLf
    s = s & "38 x 38 x 3.0~38x38x3.0~38,38,3,1,0.5" & vbLf
    s = s & "40 x 40 x 2.0~40x40x2.0~40,40,2,1,0.5" & vbLf
    s = s & "40 x 40 x 3.0~40x40x3.0~40,40,3,1,0.5" & vbLf
    s = s & "50 x 50 x 1.6~50x50x1.6~50,50,1.6,1,0.5" & vbLf
    s = s & "50 x 50 x 3.0~50x50x3.0~50,50,3,1,0.5" & vbLf
    s = s & "50 x 50 x 6.0~50x50x6.0~50,50,6,1,0.5" & vbLf
    s = s & "65 x 65 x 3.0~65x65x3.0~65,65,3,1,0.5" & vbLf
    s = s & "75 x 75 x 3.0~75x75x3.0~75,75,3,1,0.5" & vbLf
    s = s & "75 x 75 x 6.0~75x75x6.0~75,75,6,1,0.5" & vbLf
    s = s & "100 x 100 x 3.0~100x100x3.0~100,100,3,1,0.5" & vbLf
    s = s & "100 x 100 x 6.0~100x100x6.0~100,100,6,1,0.5" & vbLf
    Cat82 = s
End Function

Private Function Cat83() As String
    Dim s As String
    s = s & "#AL_RHS|Aluminium (AS/NZS 1866 / EN 755)|Rectangular tube|Rect tube|AS/NZS 1866|6060-T5|RHS|mm|Rect tube" & vbLf
    s = s & "50 x 25 x 1.6~50x25x1.6~25,50,1.6,1,0.5" & vbLf
    s = s & "50 x 25 x 3.0~50x25x3.0~25,50,3,1,0.5" & vbLf
    s = s & "64 x 38 x 1.6~64x38x1.6~38,64,1.6,1,0.5" & vbLf
    s = s & "76 x 38 x 1.6~76x38x1.6~38,76,1.6,1,0.5" & vbLf
    s = s & "76 x 38 x 3.0~76x38x3.0~38,76,3,1,0.5" & vbLf
    s = s & "100 x 50 x 3.0~100x50x3.0~50,100,3,1,0.5" & vbLf
    s = s & "100 x 50 x 4.0~100x50x4.0~50,100,4,1,0.5" & vbLf
    s = s & "150 x 50 x 3.0~150x50x3.0~50,150,3,1,0.5" & vbLf
    Cat83 = s
End Function

Private Function Cat84() As String
    Dim s As String
    s = s & "#AL_FLAT|Aluminium (AS/NZS 1866 / EN 755)|Flat bar|Flat bar|AS/NZS 1866|6060-T5|FLAT|mm|Flat bar" & vbLf
    s = s & "25 x 3~25x3~25,3" & vbLf
    s = s & "40 x 3~40x3~40,3" & vbLf
    s = s & "50 x 3~50x3~50,3" & vbLf
    s = s & "50 x 6~50x6~50,6" & vbLf
    s = s & "75 x 6~75x6~75,6" & vbLf
    s = s & "100 x 6~100x6~100,6" & vbLf
    s = s & "100 x 10~100x10~100,10" & vbLf
    Cat84 = s
End Function

Private Function Cat85() As String
    Dim s As String
    s = s & "#AL_ANGLE|Aluminium (AS/NZS 1866 / EN 755)|Equal angle|Angle|AS/NZS 1866|6060-T5|L|mm|Angle" & vbLf
    s = s & "20 x 20 x 3~20x20x3~20,20,3,1,0" & vbLf
    s = s & "25 x 25 x 3~25x25x3~25,25,3,1,0" & vbLf
    s = s & "40 x 40 x 3~40x40x3~40,40,3,1,0" & vbLf
    s = s & "50 x 50 x 3~50x50x3~50,50,3,1,0" & vbLf
    s = s & "50 x 50 x 6~50x50x6~50,50,6,1,0" & vbLf
    s = s & "75 x 75 x 6~75x75x6~75,75,6,1,0" & vbLf
    s = s & "100 x 100 x 6~100x100x6~100,100,6,1,0" & vbLf
    Cat85 = s
End Function

Private Function Cat86() As String
    Dim s As String
    s = s & "#AL_CHAN|Aluminium (AS/NZS 1866 / EN 755)|Channel|Channel|AS/NZS 1866|6060-T5|C|mm|Channel" & vbLf
    s = s & "50 x 25 x 3~50x25x3~50,25,3,3,1,0,0" & vbLf
    s = s & "76 x 38 x 4~76x38x4~76,38,4,4,1,0,0" & vbLf
    s = s & "102 x 51 x 6~102x51x6~102,51,6,6,1,0,0" & vbLf
    Cat86 = s
End Function

Private Function Cat87() As String
    Dim s As String
    s = s & "#AL_TSLOT|Aluminium (AS/NZS 1866 / EN 755)|T-slot framing (simplified)|T-slot|Industry type|6063-T5|TSLOT|mm|T-slot" & vbLf
    s = s & "20 x 20  slot 6~20x20_S6~20,20,20,6,1.8,9,5,4.2,1" & vbLf
    s = s & "20 x 40  slot 6~20x40_S6~20,40,20,6,1.8,9,5,4.2,1" & vbLf
    s = s & "30 x 30  slot 8~30x30_S8~30,30,30,8,2.5,12,8,6.8,1.5" & vbLf
    s = s & "30 x 60  slot 8~30x60_S8~30,60,30,8,2.5,12,8,6.8,1.5" & vbLf
    s = s & "40 x 40  slot 8~40x40_S8~40,40,40,8,4,14,11.5,6.8,1.5" & vbLf
    s = s & "40 x 80  slot 8~40x80_S8~40,80,40,8,4,14,11.5,6.8,1.5" & vbLf
    s = s & "45 x 45  slot 10~45x45_S10~45,45,45,10,4.5,16,13,8.5,1.5" & vbLf
    s = s & "45 x 90  slot 10~45x90_S10~45,90,45,10,4.5,16,13,8.5,1.5" & vbLf
    Cat87 = s
End Function
