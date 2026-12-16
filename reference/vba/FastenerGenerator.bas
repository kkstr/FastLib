Attribute VB_Name = "FastenerGenerator"
'===============================================================================
' FastenerGenerator - SolidWorks VBA macro
'
' Builds metric ISO fasteners as SolidWorks parts, M2 to M30 (each type in
' the sizes its standard covers). The standard follows the pitch chosen
' (fine pitch standards start at M8, ISO 261 pitches only; anything else is
' built but marked CUSTOM).
'
'   Type                                     Coarse        Fine
'   1  Hex head screw, fully threaded        ISO 4017      ISO 8676
'   2  Hex head bolt, partially threaded     ISO 4014      ISO 8765
'   3  Hex head screw, grade C               ISO 4018      -
'   4  Hex head bolt, grade C                ISO 4016      -
'   5  Hex flange bolt                       ISO 4162      -
'   6  Socket head cap screw                 ISO 4762      ISO 12474
'   7  Socket countersunk head screw         ISO 10642     -
'   8  Socket button head screw              ISO 7380-1    -
'   9  Socket button head screw, collar      ISO 7380-2    -
'   10-13 Socket set screws: flat, cone, dog, cup point   ISO 4026-4029
'   14 Hex nut                               ISO 4032      ISO 8673
'   15 Hex thin (jam) nut                    ISO 4035      ISO 8675
'   16 Hex nut, style 2 (high)               ISO 4033      ISO 8674
'   17 Hex nut, grade C                      ISO 4034      -
'   18 Hex flange nut                        ISO 4161      -
'   19 Nylon insert lock nut                 ISO 7040      ISO 10512
'   20-24 Plain washers: 7089, 7090 (chamfered), 7092 (small),
'         7093-1 (large), 7094 (extra large)
'   25-26 Dowel pins: ISO 2338 (2-30), ISO 8734 hardened (2-20)
'
' Every part carries a grade (property class 8.8, nut class 8, 200 HV, A2-70
' ...) in its Description, "Grade" property and file name. Stainless grades
' switch the material to AISI 304 / 316 unless another material was chosen.
'
' Dimensions are nominal values from the standards - check critical values
' against your copy of the standard before release.
'
' User interface:
'   If the FastenerForm UserForm is in this macro, it opens as a single
'   window (dropdowns, checkboxes, live standard / file name preview, one
'   output folder for single parts and batches, all choices remembered)
'   with a 3D preview: the real part is built in SOLIDWORKS behind the
'   window and a picture of it is shown (isometric / trimetric / side / end
'   views, mass, standard). Build with unchanged settings keeps that part.
'   Without it, the macro falls back to step-by-step prompts where Enter
'   keeps the default, B goes back, Cancel quits.
'
' Everything is checked before modelling (ValidateSpec); batches skip
' size / length combinations that can't be built and report them. A batch
' can also build the standard fine pitches, and either skip or replace
' files that already exist (read-only / checked-in files are never touched).
'
' Every part gets a "Fastener" mate reference (coincident seating face +
' concentric thread / bore), so parts snap into holes and onto each other.
'
' Build order principle: the threaded core is made first, then the features
' that should bound it - the head (fills any groove past the shank end),
' tip / point chamfers and nut countersinks (clip the thread ends).
'
' Needs SOLIDWORKS 2016 or later and the "SOLIDWORKS <year> Constant type
' library" reference (Tools > References, ticked by default in new macros).
'===============================================================================
Option Explicit

Private Const MM As Double = 0.001          ' API works in metres
Private Const PI As Double = 3.14159265358979
Private Const MATERIAL_DB As String = "SOLIDWORKS Materials"
Private Const MATERIAL_NAME As String = "Plain Carbon Steel"
Private Const NYLON_NAME As String = "Nylon 6/10"
Private Const APP_TITLE As String = "Fastener Generator"

' Fastener types
Private Const FT_HEX_SCREW As Integer = 1
Private Const FT_HEX_BOLT As Integer = 2
Private Const FT_HEX_SCREW_C As Integer = 3
Private Const FT_HEX_BOLT_C As Integer = 4
Private Const FT_FLANGE_BOLT As Integer = 5
Private Const FT_SHCS As Integer = 6
Private Const FT_CSK As Integer = 7
Private Const FT_BUTTON As Integer = 8
Private Const FT_BUTTON_COLLAR As Integer = 9
Private Const FT_SET_FLAT As Integer = 10
Private Const FT_SET_CONE As Integer = 11
Private Const FT_SET_DOG As Integer = 12
Private Const FT_SET_CUP As Integer = 13
Private Const FT_NUT As Integer = 14
Private Const FT_NUT_THIN As Integer = 15
Private Const FT_NUT_HIGH As Integer = 16
Private Const FT_NUT_C As Integer = 17
Private Const FT_NUT_FLANGE As Integer = 18
Private Const FT_NUT_NYLOC As Integer = 19
Private Const FT_WASHER As Integer = 20
Private Const FT_WASHER_CH As Integer = 21
Private Const FT_WASHER_SMALL As Integer = 22
Private Const FT_WASHER_LARGE As Integer = 23
Private Const FT_WASHER_XL As Integer = 24
Private Const FT_PIN As Integer = 25
Private Const FT_PIN_HARD As Integer = 26
Private Const FT_LAST As Integer = 26

' Menu navigation results (prompt fallback)
Private Const NAV_QUIT As Integer = 0
Private Const NAV_OK As Integer = 1
Private Const NAV_BACK As Integer = -1
Private Const NAV_STAY As Integer = 2

'-------------------------------------------------------------------------------
' Size tables (mm). One value per size; "-" = not in that standard.
' Columns:              M2   M2.5 M3   M4   M5   M6   M8   M10  M12  M14  M16  M20  M24  M30
'-------------------------------------------------------------------------------
Private Const MET_LABELS As String = "M2 M2.5 M3 M4 M5 M6 M8 M10 M12 M14 M16 M20 M24 M30"
Private Const MET_D As String = "2 2.5 3 4 5 6 8 10 12 14 16 20 24 30"
Private Const MET_P As String = "0.4 0.45 0.5 0.7 0.8 1 1.25 1.5 1.75 2 2 2.5 3 3.5"
Private Const HEX_S As String = "4 5 5.5 7 8 10 13 16 18 21 24 30 36 46"                 ' ISO 4014/4017/4032
Private Const HEX_K As String = "1.4 1.7 2 2.8 3.5 4 5.3 6.4 7.5 8.8 10 12.5 15 18.7"     ' ISO 4014/4017
Private Const NUT_M As String = "1.6 2 2.4 3.2 4.7 5.2 6.8 8.4 10.8 12.8 14.8 18 21.5 25.6" ' ISO 4032
Private Const NUT_DW As String = "3.1 4.1 4.6 5.9 6.9 8.9 11.6 14.6 16.6 19.6 22.5 27.7 33.2 42.7"
Private Const THIN_M As String = "1.2 1.6 1.8 2.2 2.7 3.2 4 5 6 7 8 10 12 15"             ' ISO 4035
Private Const HIGH_M As String = "- - - - 5.1 5.7 7.5 9.3 12 14.1 16.4 20.3 23.9 28.6"   ' ISO 4033
Private Const NUTC_M As String = "- - - - 5.6 6.4 7.9 9.5 12.2 13.9 15.9 19 22.3 26.4"   ' ISO 4034
Private Const NYL_H As String = "- - 4.5 6 6.8 8 9.5 11.5 14 16 18 22 27 32"             ' ISO 7040
Private Const SHCS_DK As String = "3.8 4.5 5.5 7 8.5 10 13 16 18 21 24 30 36 45"         ' ISO 4762
Private Const SHCS_S As String = "1.5 2 2.5 3 4 5 6 8 10 12 14 17 19 22"
Private Const SHCS_T As String = "1 1.1 1.3 2 2.5 3 4 5 6 7 8 10 12 15.5"
Private Const CSK_DK As String = "4.7 5.88 6.72 8.96 11.2 13.44 17.92 22.4 26.88 30.8 33.6 40.32 - -"  ' ISO 10642
Private Const CSK_S As String = "1.3 1.5 2 2.5 3 4 5 6 8 10 10 12 - -"
Private Const CSK_T As String = "0.75 1 1.1 1.5 1.9 2.2 3 3.6 4.3 4.5 4.8 5.6 - -"
Private Const BTN_DK As String = "- - 5.7 7.6 9.5 10.5 14 17.5 21 - 28 - - -"            ' ISO 7380-1
Private Const BTN_K As String = "- - 1.65 2.2 2.75 3.3 4.4 5.5 6.6 - 8.8 - - -"          ' (and 7380-2)
Private Const BTN_S As String = "- - 2 2.5 3 4 5 6 8 - 10 - - -"
Private Const BTN_T As String = "- - 1.04 1.3 1.56 2.08 2.6 3.12 4.16 - 5.2 - - -"
Private Const BTN2_DK As String = "- - 5.2 7.2 8.8 10 13.2 16.5 19.4 - 26 - - -"          ' ISO 7380-2 dome
Private Const BTN2_DC As String = "- - 6.9 9.4 11.8 13.6 17.8 21.9 26 - 34 - - -"         ' ISO 7380-2 collar
Private Const BTN2_C As String = "- - 0.7 0.8 1 1.2 1.5 2 2.4 - 2.8 - - -"
Private Const FLB_S As String = "- - - - 7 8 10 13 15 18 21 - - -"                         ' ISO 4162
Private Const FLB_K As String = "- - - - 5.6 6.8 8.5 9.7 11.9 12.9 15.1 - - -"
Private Const FLB_DC As String = "- - - - 11.4 13.6 17 20.8 24.7 28.6 32.8 - - -"
Private Const FLB_C As String = "- - - - 1 1.1 1.2 1.5 1.8 2.1 2.4 - - -"
Private Const FLN_S As String = "- - - - 8 10 13 15 18 21 24 30 - -"                       ' ISO 4161
Private Const FLN_M As String = "- - - - 5 6 8 10 12 14 16 20 - -"
Private Const FLN_DC As String = "- - - - 11.8 14.2 17.9 21.8 26 29.9 34.5 42.8 - -"
Private Const FLN_C As String = "- - - - 1 1.1 1.2 1.5 1.8 2.1 2.4 3 - -"
Private Const SET_S As String = "0.9 1.3 1.5 2 2.5 3 4 5 6 - 8 10 12 -"                    ' ISO 4026-4029
Private Const SET_T As String = "0.8 1.2 1.2 1.5 2 2 3 4 4.8 - 6.4 8 10 -"
Private Const SET_DP As String = "1 1.5 2 2.5 3.5 4 5.5 7 8.5 - 12 15 18 -"
Private Const SET_Z As String = "0.5 0.63 0.75 1 1.25 1.5 2 2.5 3 - 4 5 6 -"
Private Const SET_DZ As String = "1 1.2 1.4 2 2.5 3 5 6 8 - 10 14 16 -"
Private Const W89_D1 As String = "2.2 2.7 3.2 4.3 5.3 6.4 8.4 10.5 13 15 17 21 25 31"     ' ISO 7089 / 7090 / 7092
Private Const W89_D2 As String = "5 6 7 9 10 12 16 20 24 28 30 37 44 56"
Private Const W89_H As String = "0.3 0.5 0.5 0.8 1 1.6 1.6 2 2.5 2.5 3 3 4 4"
Private Const W92_D2 As String = "4.5 5 6 8 9 11 15 18 20 24 28 34 39 50"                  ' ISO 7092
Private Const W92_H As String = "0.3 0.5 0.5 0.5 1 1.6 1.6 1.6 2 2.5 2.5 3 4 4"
Private Const W93_D1 As String = "- - 3.2 4.3 5.3 6.4 8.4 10.5 13 15 17 22 26 33"         ' ISO 7093-1
Private Const W93_D2 As String = "- - 9 12 15 18 24 30 37 44 50 60 72 92"
Private Const W93_H As String = "- - 0.8 1 1.2 1.6 2 2.5 3 3 3 4 5 6"
Private Const W94_D1 As String = "- - - - 5.5 6.6 9 11 13.5 15.5 17.5 22 26 33"          ' ISO 7094
Private Const W94_D2 As String = "- - - - 18 22 28 34 44 50 56 72 85 105"
Private Const W94_H As String = "- - - - 2 2 3 3 4 4 5 6 6 6"
Private Const PIN_LABELS As String = "2 2.5 3 4 5 6 8 10 12 16 20 25 30"                   ' ISO 2338 (8734 to 20)
Private Const PIN_C As String = "0.35 0.4 0.5 0.63 0.8 1.2 1.6 2 2.5 3 3.5 4 5"
' ISO 261 pitch series, coarsest first
Private Const PITCH_SERIES As String = "4 3.5 3 2.5 2 1.75 1.5 1.25 1 0.8 0.75 0.7 0.6 0.5 0.45 0.4 0.35 0.25 0.2"

' One fastener's dimensions (mm). Fields that don't apply stay 0.
Private Type FSpec
    Size As String
    d As Double        ' nominal / thread diameter
    P As Double        ' pitch (coarse unless changed)
    PStd As Double     ' standard coarse pitch
    s As Double        ' hex across flats (head / nut)
    k As Double        ' hex head height (total, incl. flange)
    m As Double        ' nut height (nyloc: hex part height)
    dk As Double       ' socket screw head diameter
    kSh As Double      ' socket screw head height
    sSock As Double    ' hex socket across flats
    tSock As Double    ' hex socket depth
    wd1 As Double      ' washer inside diameter
    wd2 As Double      ' washer outside diameter
    wh As Double       ' washer thickness
    dc As Double       ' flange / collar diameter
    c As Double        ' flange / collar thickness
    dp As Double       ' set screw point diameter (flat / dog)
    zDog As Double     ' dog point length
    dz As Double       ' cup point diameter
    hN As Double       ' nyloc overall height
    dw As Double       ' nut washer face diameter
    cPin As Double     ' dowel pin end chamfer
End Type

' Build options
Private Type FOpts
    ThreadMode As Integer      ' 0 = none, 1 = cosmetic, 2 = modelled Thread feature
    LeftHand As Boolean
    TipChamfer As Boolean      ' headed screws
    TipChamferSize As Double   ' mm, 0 = automatic
    HeadChamfer As Boolean     ' hex heads
    NutChamfer As Boolean      ' hex nut faces
    NutCountersink As Boolean  ' 120 deg bore countersinks
    WasherFace As Boolean      ' ISO 4032/4033/4034 nuts: washer face on the bearing side
    TopDiaFactor As Double     ' hex chamfer: face dia = factor x across flats
    ChamferAngle As Double     ' hex chamfer angle from the face (deg)
    ThreadLen As Double        ' mm from tip, 0 = per standard
    Material As String
    Grade As String            ' property class / hardness; "" or unknown = the type's usual one
    Custom As Boolean          ' something differs from the standard
End Type

Private swApp As Object
Private gOpt As FOpts
Private gStep As String       ' current build step, for error reporting
Private gFirstErr As String   ' first batch failure, shown in summary
Private gTemplate As String   ' part template path used for this run
Private gTipDir As Double     ' +1/-1: model Z direction from the Front Plane to the far end
Private gSide As Double       ' sketch X = gSide * model Z on the Right Plane (0 = unknown)
Private gChoice As Variant    ' result handed back by the form
Private gInsertFeat As Object ' Nyloc nylon insert feature (for its material / colour)
Private gSubmitted As Boolean
Private gMatWarn As String    ' set when the material name wasn't found in the library
Private gBatchFine As Boolean ' batch: also build the standard fine pitches
Private gOverwrite As Boolean ' batch: replace files that already exist
Private gPrev As Object       ' preview part built from the window (kept if Build matches it)
Private gPrevSig As String    ' settings the preview part was built with
Private gPrevImg As Long      ' alternates the preview picture file name
Private gUseModel As Object   ' BuildSingle: use this part instead of building again

'===============================================================================
' Entry point
'===============================================================================
Sub main()
    Set swApp = Application.SldWorks
    gTemplate = ""
    gSubmitted = False
    gBatchFine = False: gOverwrite = False
    SetDefaultOptions

    ' Use the form if it's in this macro, otherwise the prompt menus
    Dim frm As Object, errText As String
    On Error Resume Next
    Set frm = VBA.UserForms.Add("FastenerForm")
    If Err.Number <> 0 Then errText = Err.Description
    On Error GoTo 0

    If frm Is Nothing Then
        ' The window has opened before, so this is a real problem - say so
        If GetSetting("FastenerGenerator", "Form", "Seen", "0") = "1" Then
            MsgBox "The Fastener Generator window couldn't open:" & vbCrLf & errText & vbCrLf & vbCrLf & _
                   "Using the step-by-step prompts instead. Check the FastenerForm code is the latest " & _
                   "version and that the form is still named FastenerForm.", vbExclamation, APP_TITLE
        End If
        RunPrompts
    Else
        SaveSetting "FastenerGenerator", "Form", "Seen", "1"
        frm.Show
        On Error Resume Next
        Unload frm
        On Error GoTo 0
        If gSubmitted Then RunChoice gChoice Else FG_ClosePreview
    End If
End Sub

'===============================================================================
' Type registry
'===============================================================================
Private Function FtName(ByVal t As Integer) As String
    FtName = Choose(t, "Hex head screw, fully threaded", "Hex head bolt, partially threaded", _
        "Hex head screw, grade C", "Hex head bolt, grade C", "Hex flange bolt", _
        "Socket head cap screw", "Socket countersunk head screw", "Socket button head screw", _
        "Socket button head screw with collar", "Set screw, flat point", "Set screw, cone point", _
        "Set screw, dog point", "Set screw, cup point", "Hex nut", "Hex thin (jam) nut", _
        "Hex nut, style 2 (high)", "Hex nut, grade C", "Hex flange nut", "Nylon insert lock nut", _
        "Plain washer", "Plain washer, chamfered", "Plain washer, small series", _
        "Plain washer, large series", "Plain washer, extra large", "Dowel pin", "Dowel pin, hardened")
End Function

Private Function CoarseStd(ByVal t As Integer) As String
    CoarseStd = Choose(t, "ISO 4017", "ISO 4014", "ISO 4018", "ISO 4016", "ISO 4162", "ISO 4762", _
        "ISO 10642", "ISO 7380-1", "ISO 7380-2", "ISO 4026", "ISO 4027", "ISO 4028", "ISO 4029", _
        "ISO 4032", "ISO 4035", "ISO 4033", "ISO 4034", "ISO 4161", "ISO 7040", "ISO 7089", _
        "ISO 7090", "ISO 7092", "ISO 7093-1", "ISO 7094", "ISO 2338", "ISO 8734")
End Function

Private Function FineStd(ByVal t As Integer) As String
    FineStd = Choose(t, "ISO 8676", "ISO 8765", "-", "-", "-", "ISO 12474", "-", "-", "-", _
        "-", "-", "-", "-", "ISO 8673", "ISO 8675", "ISO 8674", "-", "-", "ISO 10512", _
        "-", "-", "-", "-", "-", "-", "-")
End Function

Private Function DescName(ByVal t As Integer) As String
    DescName = Choose(t, "HEX HEAD SCREW", "HEX HEAD BOLT", "HEX HEAD SCREW GRADE C", "HEX HEAD BOLT GRADE C", _
        "HEX FLANGE BOLT", "SOCKET HEAD CAP SCREW", "SOCKET COUNTERSUNK SCREW", _
        "SOCKET BUTTON HEAD SCREW", "SOCKET BUTTON HEAD SCREW WITH COLLAR", "SET SCREW FLAT POINT", _
        "SET SCREW CONE POINT", "SET SCREW DOG POINT", "SET SCREW CUP POINT", "HEX NUT", _
        "HEX THIN NUT", "HEX NUT STYLE 2", "HEX NUT GRADE C", "HEX FLANGE NUT", "NYLON INSERT LOCK NUT", _
        "PLAIN WASHER", "PLAIN WASHER CHAMFERED", "PLAIN WASHER SMALL", "PLAIN WASHER LARGE", _
        "PLAIN WASHER EXTRA LARGE", "DOWEL PIN", "DOWEL PIN HARDENED")
End Function

' Geometry family
Private Function Fam(ByVal t As Integer) As String
    Select Case t
        Case FT_HEX_SCREW To FT_HEX_BOLT_C: Fam = "hex"
        Case FT_FLANGE_BOLT: Fam = "flange"
        Case FT_SHCS: Fam = "shcs"
        Case FT_CSK: Fam = "csk"
        Case FT_BUTTON, FT_BUTTON_COLLAR: Fam = "button"
        Case FT_SET_FLAT To FT_SET_CUP: Fam = "set"
        Case FT_NUT To FT_NUT_C: Fam = "nut"
        Case FT_NUT_FLANGE: Fam = "nutflange"
        Case FT_NUT_NYLOC: Fam = "nyloc"
        Case FT_WASHER To FT_WASHER_XL: Fam = "washer"
        Case Else: Fam = "pin"
    End Select
End Function

Private Function IsHeadedScrew(ByVal t As Integer) As Boolean
    Select Case Fam(t)
        Case "hex", "flange", "shcs", "csk", "button": IsHeadedScrew = True
    End Select
End Function

Private Function IsNut(ByVal t As Integer) As Boolean
    Select Case Fam(t)
        Case "nut", "nutflange", "nyloc": IsNut = True
    End Select
End Function

Private Function IsPin(ByVal t As Integer) As Boolean
    IsPin = (Fam(t) = "pin")
End Function

Private Function HasThread(ByVal t As Integer) As Boolean
    HasThread = IsHeadedScrew(t) Or Fam(t) = "set" Or IsNut(t)
End Function

Private Function NeedsLength(ByVal t As Integer) As Boolean
    NeedsLength = IsHeadedScrew(t) Or Fam(t) = "set" Or IsPin(t)
End Function

Private Function IsHexHead(ByVal t As Integer) As Boolean
    IsHexHead = (Fam(t) = "hex" Or Fam(t) = "flange")
End Function

' Which options apply: tokens THR LEN TIP HEAD NCH NCS WF FINE
Private Function OptFlags(ByVal t As Integer) As String
    Dim f As String
    If HasThread(t) Then f = f & " THR"
    If NeedsLength(t) Then f = f & " LEN"
    If IsHeadedScrew(t) Then f = f & " TIP"
    If IsHexHead(t) Or t = FT_SHCS Then f = f & " HEAD"
    If IsNut(t) Then f = f & " NCH NCS"
    If t = FT_NUT Or t = FT_NUT_HIGH Or t = FT_NUT_C Then f = f & " WF"
    If FineStd(t) <> "-" Then f = f & " FINE"
    OptFlags = f & " "
End Function

'===============================================================================
' Size data
'===============================================================================
Private Function Tv(ByVal tbl As String, ByVal i As Integer) As Double
    Dim v As String
    v = Split(tbl, " ")(i)
    If v = "-" Then Tv = -1 Else Tv = Val(v)
End Function

Private Function SizeLabels(ByVal t As Integer) As Variant
    If IsPin(t) Then SizeLabels = Split(PIN_LABELS, " ") Else SizeLabels = Split(MET_LABELS, " ")
End Function

Private Function SizeIndex(ByVal t As Integer, ByVal size As String) As Integer
    Dim labels As Variant, i As Integer
    labels = SizeLabels(t)
    SizeIndex = -1
    For i = 0 To UBound(labels)
        If labels(i) = size Then SizeIndex = i: Exit Function
    Next i
End Function

' Sizes this type exists in
Private Function SizeList(ByVal t As Integer) As Variant
    Dim labels As Variant, i As Integer, sp As FSpec, out As String
    labels = SizeLabels(t)
    For i = 0 To UBound(labels)
        If GetSpec(t, CStr(labels(i)), sp) Then out = out & IIf(out = "", "", " ") & labels(i)
    Next i
    SizeList = Split(out, " ")
End Function

Private Function NormaliseSize(ByVal t As Integer, ByVal s As String) As String
    s = UCase(Trim(s))
    If IsPin(t) Then
        s = Replace(Replace(s, "M", ""), "D", "")
    ElseIf Left(s, 1) <> "M" Then
        s = "M" & s
    End If
    NormaliseSize = s
End Function

Private Function GetSpec(ByVal t As Integer, ByVal size As String, sp As FSpec) As Boolean
    Dim i As Integer, blank As FSpec
    sp = blank
    i = SizeIndex(t, size)
    If i < 0 Then Exit Function
    sp.Size = size

    If IsPin(t) Then
        sp.d = Val(size): sp.cPin = Tv(PIN_C, i)
        If t = FT_PIN_HARD And sp.d > 20 Then Exit Function      ' ISO 8734 stops at 20
        GetSpec = True
        Exit Function
    End If

    sp.d = Tv(MET_D, i): sp.P = Tv(MET_P, i): sp.PStd = sp.P
    Select Case t
        Case FT_HEX_SCREW, FT_HEX_BOLT, FT_HEX_SCREW_C, FT_HEX_BOLT_C
            sp.s = Tv(HEX_S, i): sp.k = Tv(HEX_K, i)
        Case FT_FLANGE_BOLT
            sp.s = Tv(FLB_S, i): sp.k = Tv(FLB_K, i): sp.dc = Tv(FLB_DC, i): sp.c = Tv(FLB_C, i)
        Case FT_SHCS
            sp.dk = Tv(SHCS_DK, i): sp.kSh = sp.d: sp.sSock = Tv(SHCS_S, i): sp.tSock = Tv(SHCS_T, i)
        Case FT_CSK
            sp.dk = Tv(CSK_DK, i): sp.kSh = (sp.dk - sp.d) / 2          ' 90 deg head
            sp.sSock = Tv(CSK_S, i): sp.tSock = Tv(CSK_T, i)
        Case FT_BUTTON, FT_BUTTON_COLLAR
            sp.dk = Tv(BTN_DK, i): sp.kSh = Tv(BTN_K, i): sp.sSock = Tv(BTN_S, i): sp.tSock = Tv(BTN_T, i)
            If t = FT_BUTTON_COLLAR Then sp.dk = Tv(BTN2_DK, i): sp.dc = Tv(BTN2_DC, i): sp.c = Tv(BTN2_C, i)
        Case FT_SET_FLAT To FT_SET_CUP
            sp.sSock = Tv(SET_S, i): sp.tSock = Tv(SET_T, i)
            sp.dp = Tv(SET_DP, i): sp.zDog = Tv(SET_Z, i): sp.dz = Tv(SET_DZ, i)
        Case FT_NUT
            sp.s = Tv(HEX_S, i): sp.m = Tv(NUT_M, i): sp.dw = Tv(NUT_DW, i)
        Case FT_NUT_THIN
            sp.s = Tv(HEX_S, i): sp.m = Tv(THIN_M, i)
        Case FT_NUT_HIGH
            sp.s = Tv(HEX_S, i): sp.m = Tv(HIGH_M, i): sp.dw = Tv(NUT_DW, i)
        Case FT_NUT_C
            sp.s = Tv(HEX_S, i): sp.m = Tv(NUTC_M, i): sp.dw = Tv(NUT_DW, i)
        Case FT_NUT_FLANGE
            sp.s = Tv(FLN_S, i): sp.m = Tv(FLN_M, i): sp.dc = Tv(FLN_DC, i): sp.c = Tv(FLN_C, i)
        Case FT_NUT_NYLOC
            sp.s = Tv(HEX_S, i): sp.m = Tv(NUT_M, i): sp.hN = Tv(NYL_H, i)
        Case FT_WASHER, FT_WASHER_CH
            sp.wd1 = Tv(W89_D1, i): sp.wd2 = Tv(W89_D2, i): sp.wh = Tv(W89_H, i)
        Case FT_WASHER_SMALL
            sp.wd1 = Tv(W89_D1, i): sp.wd2 = Tv(W92_D2, i): sp.wh = Tv(W92_H, i)
        Case FT_WASHER_LARGE
            sp.wd1 = Tv(W93_D1, i): sp.wd2 = Tv(W93_D2, i): sp.wh = Tv(W93_H, i)
        Case FT_WASHER_XL
            sp.wd1 = Tv(W94_D1, i): sp.wd2 = Tv(W94_D2, i): sp.wh = Tv(W94_H, i)
    End Select

    ' "-" in a table comes back negative: size not in this standard
    If sp.s < 0 Or sp.k < 0 Or sp.m < 0 Or sp.dk < 0 Or sp.kSh < 0 Or sp.sSock < 0 Or _
       sp.tSock < 0 Or sp.wd1 < 0 Or sp.wd2 < 0 Or sp.wh < 0 Or sp.dc < 0 Or sp.c < 0 Or _
       sp.dp < 0 Or sp.zDog < 0 Or sp.dz < 0 Or sp.hN < 0 Or sp.dw < 0 Then Exit Function
    ' Grade C products and ISO 7090 start at M5
    If (t = FT_HEX_SCREW_C Or t = FT_HEX_BOLT_C Or t = FT_NUT_C Or t = FT_WASHER_CH) And sp.d < 5 Then Exit Function
    GetSpec = True
End Function

' ISO 261 fine pitches covered by the fine-pitch fastener standards (from M8)
Private Function FinePitches(ByVal size As String) As String
    Select Case size
        Case "M8": FinePitches = "1"
        Case "M10": FinePitches = "1.25 or 1"
        Case "M12": FinePitches = "1.5 or 1.25"
        Case "M14": FinePitches = "1.5"
        Case "M16": FinePitches = "1.5"
        Case "M20": FinePitches = "1.5 or 2"
        Case "M24": FinePitches = "2"
        Case "M30": FinePitches = "2"
        Case Else: FinePitches = ""
    End Select
End Function

'===============================================================================
' Grades (property class / hardness class)
'===============================================================================
' Common classes for each type, "|"-separated; * marks the usual one.
'   Bolts and screws ISO 898-1 / 3506-1, nuts ISO 898-2 / 3506-2, set screws
'   ISO 898-5 / 3506-3, washers by hardness, pins by type and material.
Private Function GradeSpec(ByVal t As Integer) As String
    Select Case t
        Case FT_HEX_SCREW, FT_HEX_BOLT: GradeSpec = "5.6|*8.8|10.9|A2-70|A4-70|A4-80"
        Case FT_HEX_SCREW_C, FT_HEX_BOLT_C: GradeSpec = "*4.6|4.8"
        Case FT_FLANGE_BOLT: GradeSpec = "*8.8|10.9|A2-70"
        Case FT_SHCS: GradeSpec = "8.8|10.9|*12.9|A2-70|A4-70|A4-80"
        Case FT_CSK, FT_BUTTON, FT_BUTTON_COLLAR: GradeSpec = "8.8|*10.9|12.9|A2-70|A4-70"
        Case FT_SET_FLAT To FT_SET_CUP: GradeSpec = "*45H|A1-12H|A2-21H|A4-21H"
        Case FT_NUT: GradeSpec = "6|*8|10|A2-70|A4-70|A4-80"
        Case FT_NUT_THIN: GradeSpec = "*04|05|A2-035|A4-035"
        Case FT_NUT_HIGH: GradeSpec = "9|*10|12"
        Case FT_NUT_C: GradeSpec = "4|*5"
        Case FT_NUT_FLANGE: GradeSpec = "*8|10|12|A2-70"
        Case FT_NUT_NYLOC: GradeSpec = "5|*8|10|A2-70|A4-70"
        Case FT_WASHER To FT_WASHER_LARGE: GradeSpec = "*200 HV|300 HV|A2|A4"
        Case FT_WASHER_XL: GradeSpec = "*100 HV"
        Case FT_PIN: GradeSpec = "*St|A1"
        Case Else: GradeSpec = "*A-St|B-St|C1"
    End Select
End Function

Private Function GradeList(ByVal t As Integer) As Variant
    GradeList = Split(Replace(GradeSpec(t), "*", ""), "|")
End Function

Private Function DefaultGrade(ByVal t As Integer) As String
    Dim g As Variant, i As Integer
    g = Split(GradeSpec(t), "|")
    DefaultGrade = Replace(g(0), "*", "")
    For i = 0 To UBound(g)
        If Left(g(i), 1) = "*" Then DefaultGrade = Mid(g(i), 2)
    Next i
End Function

Private Function GradeOK(ByVal t As Integer, ByVal g As String) As Boolean
    Dim lst As Variant, i As Integer
    lst = GradeList(t)
    For i = 0 To UBound(lst)
        If lst(i) = g Then GradeOK = True: Exit Function
    Next i
End Function

' The grade in use: the chosen one if this type has it, else the usual one
Private Function EffGrade(ByVal t As Integer) As String
    If GradeOK(t, gOpt.Grade) Then EffGrade = gOpt.Grade Else EffGrade = DefaultGrade(t)
End Function

' Material that goes with a grade (stainless grades start A1 / A2 / A4)
Private Function GradeMaterial(ByVal g As String) As String
    Select Case UCase(Left(g, 2))
        Case "A1", "A2": GradeMaterial = "AISI 304"
        Case "A4": GradeMaterial = "AISI 316 Stainless Steel Sheet (SS)"
        Case Else: GradeMaterial = MATERIAL_NAME
    End Select
End Function

Private Function PitchIsStandard(ByVal t As Integer, sp As FSpec) As Boolean
    Dim opts As Variant, i As Long
    If Not HasThread(t) Then PitchIsStandard = True: Exit Function
    If sp.P = sp.PStd Then PitchIsStandard = True: Exit Function
    If FineStd(t) = "-" Or FinePitches(sp.Size) = "" Then Exit Function
    opts = Split(FinePitches(sp.Size), " or ")
    For i = LBound(opts) To UBound(opts)
        If Abs(Val(opts(i)) - sp.P) < 0.000001 Then PitchIsStandard = True: Exit Function
    Next i
End Function

Private Function MinorDia(sp As FSpec) As Double
    MinorDia = sp.d - 1.082532 * sp.P          ' ISO internal minor diameter D1
End Function

Private Function ExtMinorDia(sp As FSpec) As Double
    ExtMinorDia = sp.d - 1.226869 * sp.P       ' ISO external minor diameter d3
End Function

'===============================================================================
' Lengths
'===============================================================================
Private Function StdLengths() As Variant
    StdLengths = Array(3, 4, 5, 6, 8, 10, 12, 16, 20, 25, 30, 35, 40, 45, 50, 55, 60, 65, 70, _
                       80, 90, 100, 110, 120, 130, 140, 150, 160, 180, 200, 220, 240, 260, 280, 300)
End Function

' Batch length range per type (approximates the ISO preferred ranges)
Private Function MinLength(ByVal t As Integer, sp As FSpec) As Double
    Select Case t
        Case FT_HEX_BOLT, FT_HEX_BOLT_C, FT_FLANGE_BOLT: MinLength = 3.5 * sp.d + 6
        Case FT_CSK: MinLength = 1.5 * sp.d
        Case FT_BUTTON, FT_BUTTON_COLLAR: MinLength = 1.25 * sp.d
        Case FT_SET_FLAT To FT_SET_CUP: MinLength = sp.d
        Case Else: MinLength = 2 * sp.d
    End Select
    If MinLength < 3 Then MinLength = 3
End Function

Private Function MaxLength(ByVal t As Integer, sp As FSpec) As Double
    Select Case t
        Case FT_CSK: MaxLength = 8 * sp.d
        Case FT_BUTTON, FT_BUTTON_COLLAR, FT_SET_FLAT To FT_SET_CUP: MaxLength = 5 * sp.d
        Case Else: MaxLength = 10 * sp.d
    End Select
    If MaxLength > 300 Then MaxLength = 300
End Function

Private Function DefaultLength(ByVal t As Integer, sp As FSpec) As Double
    Dim target As Double, best As Double, v As Variant
    Select Case Fam(t)
        Case "set": target = 2 * sp.d
        Case "button", "csk": target = 2.5 * sp.d
        Case Else: target = 4 * sp.d
    End Select
    Dim lens As Variant
    lens = StdLengths()
    best = 0
    For Each v In lens
        If v >= MinLength(t, sp) And v <= MaxLength(t, sp) Then
            If best = 0 Or Abs(v - target) < Abs(best - target) Then best = v
        End If
    Next v
    If best = 0 Then best = target
    DefaultLength = best
End Function

' Shank length: countersunk screws are measured overall, everything else under the head
Private Function ShankLen(ByVal t As Integer, sp As FSpec, ByVal L As Double) As Double
    If t = FT_CSK Then ShankLen = L - sp.kSh Else ShankLen = L
End Function

' Thread length from the tip, per standard:
'   ISO 4014 / 4016 / 4162 / 8765  b = 2d+6 (L<=125), 2d+12 (L<=200), 2d+25
'   ISO 4762 / 12474 / 10642       b = 2d+12 (reference)
'   everything else                threaded to the head
Private Function ThreadLength(ByVal t As Integer, sp As FSpec, ByVal L As Double) As Double
    Dim sh As Double
    sh = ShankLen(t, sp, L)
    If gOpt.ThreadLen > 0 Then
        ThreadLength = gOpt.ThreadLen
    Else
        Select Case t
            Case FT_HEX_BOLT, FT_HEX_BOLT_C, FT_FLANGE_BOLT: ThreadLength = BoltThreadB(sp, L)
            Case FT_SHCS, FT_CSK: ThreadLength = 2 * sp.d + 12
            Case Else: ThreadLength = sh
        End Select
    End If
    If ThreadLength > sh Then ThreadLength = sh
    If ThreadLength < sp.P Then ThreadLength = sp.P
End Function

Private Function BoltThreadB(sp As FSpec, ByVal L As Double) As Double
    If L <= 125 Then
        BoltThreadB = 2 * sp.d + 6
    ElseIf L <= 200 Then
        BoltThreadB = 2 * sp.d + 12
    Else
        BoltThreadB = 2 * sp.d + 25
    End If
End Function

' ISO 4014 / 4016 bolt too short to keep a plain shank? (ISO 4162 flange
' bolts are simply threaded further up when short)
Private Function BoltTooShort(ByVal t As Integer, sp As FSpec, ByVal L As Double) As Boolean
    If t = FT_HEX_BOLT Or t = FT_HEX_BOLT_C Then BoltTooShort = (L < BoltThreadB(sp, L) + 2 * sp.P)
End Function

' The fully threaded product to use instead of a short bolt
Private Function ScrewForBolt(ByVal t As Integer) As Integer
    If t = FT_HEX_BOLT_C Then ScrewForBolt = FT_HEX_SCREW_C Else ScrewForBolt = FT_HEX_SCREW
End Function

' 45 deg tip chamfer depth (radial, mm): tip face below the thread root
'   M3 0.55 | M6 1.05 | M8 1.35 | M12 1.95 | M16 2.35 | M24 3.5
Private Function TipChamfer(sp As FSpec) As Double
    Const THREAD_FACTOR As Double = 1.25                 ' x thread depth
    Const DIA_FACTOR As Double = 0.05                    ' + x nominal dia
    If gOpt.TipChamferSize > 0 Then TipChamfer = gOpt.TipChamferSize: Exit Function
    TipChamfer = THREAD_FACTOR * (sp.d - ExtMinorDia(sp)) / 2 + DIA_FACTOR * sp.d
    TipChamfer = Round(TipChamfer * 20, 0) / 20
End Function

Private Function AutoTipChamfer(sp As FSpec) As Double
    Dim keep As Double
    keep = gOpt.TipChamferSize: gOpt.TipChamferSize = 0
    AutoTipChamfer = TipChamfer(sp)
    gOpt.TipChamferSize = keep
End Function

Private Function AutoThreadLength(ByVal t As Integer, sp As FSpec, ByVal L As Double) As Double
    Dim keep As Double
    keep = gOpt.ThreadLen: gOpt.ThreadLen = 0
    AutoThreadLength = ThreadLength(t, sp, L)
    gOpt.ThreadLen = keep
End Function

'===============================================================================
' Running a set of choices (from the form)
'===============================================================================
' Choice array: 0 type, 1 size, 2 pitch, 3 length, 4 mode (1 single, 2 batch),
' 5 folder, 6 thread mode, 7 LH, 8 tip, 9 head, 10 nut chamfer, 11 countersink,
' 12 washer face, 13 material, 14 dim keys (array), 15 dim values (array),
' 16 part template path, 17 save single parts to the output folder (Boolean),
' 18 grade, 19 batch: fine pitches too (Boolean), 20 batch: replace existing (Boolean)
Private Sub RunChoice(ch As Variant)
    Dim t As Integer, sp As FSpec, L As Double
    If Not ApplyChoice(ch, t, sp, L) Then FG_ClosePreview: Exit Sub
    If ch(4) = 2 Then
        FG_ClosePreview
        RunBatch t, CStr(ch(5))
    Else
        gOpt.Custom = IsCustom(t, sp, L)
        ' The preview part already shows exactly this: keep it instead of building again
        If PreviewAlive() And ChoiceSig(ch) = gPrevSig Then
            Set gUseModel = gPrev
            Set gPrev = Nothing: gPrevSig = ""
        Else
            FG_ClosePreview
        End If
        If UBound(ch) >= 17 Then
            BuildSingle t, sp, L, IIf(ch(17), CStr(ch(5)), "")
        Else
            BuildSingle t, sp, L
        End If
    End If
End Sub

' Fills options and spec from a choice array. False if the size is unknown.
Private Function ApplyChoice(ch As Variant, t As Integer, sp As FSpec, L As Double) As Boolean
    Dim i As Integer, keys As Variant, vals As Variant
    t = ch(0)
    If Not GetSpec(t, CStr(ch(1)), sp) Then Exit Function
    If HasThread(t) And ch(2) > 0 Then sp.P = ch(2)
    L = ch(3)
    gOpt.ThreadMode = ch(6): gOpt.LeftHand = ch(7)
    gOpt.TipChamfer = ch(8): gOpt.HeadChamfer = ch(9)
    gOpt.NutChamfer = ch(10): gOpt.NutCountersink = ch(11): gOpt.WasherFace = ch(12)
    If Trim(CStr(ch(13))) <> "" Then gOpt.Material = ch(13)
    If UBound(ch) >= 16 Then
        If TemplateOK(Trim(Replace(CStr(ch(16)), """", ""))) Then gTemplate = Trim(Replace(CStr(ch(16)), """", ""))
    End If
    gOpt.Grade = ""
    If UBound(ch) >= 18 Then gOpt.Grade = Trim(CStr(ch(18)))
    gBatchFine = False: gOverwrite = False
    If UBound(ch) >= 20 Then gBatchFine = CBool(ch(19)): gOverwrite = CBool(ch(20))
    gOpt.ThreadLen = 0: gOpt.TipChamferSize = 0
    gOpt.TopDiaFactor = 0.95: gOpt.ChamferAngle = 30
    keys = ch(14): vals = ch(15)
    If IsArray(keys) Then
        For i = LBound(keys) To UBound(keys)
            SetDimVal t, sp, L, CStr(keys(i)), CDbl(vals(i))
        Next i
    End If
    ApplyChoice = True
End Function

' Anything that departs from the standard table marks the part CUSTOM
Private Function IsCustom(ByVal t As Integer, sp As FSpec, ByVal L As Double) As Boolean
    Dim std As FSpec
    GetSpec t, sp.Size, std
    IsCustom = Not PitchIsStandard(t, sp) _
        Or Differs(sp.s, std.s) Or Differs(sp.k, std.k) Or Differs(sp.m, std.m) _
        Or Differs(sp.dk, std.dk) Or Differs(sp.kSh, std.kSh) Or Differs(sp.sSock, std.sSock) _
        Or Differs(sp.tSock, std.tSock) Or Differs(sp.wd1, std.wd1) Or Differs(sp.wd2, std.wd2) _
        Or Differs(sp.wh, std.wh) Or Differs(sp.dc, std.dc) Or Differs(sp.c, std.c) _
        Or Differs(sp.dp, std.dp) Or Differs(sp.zDog, std.zDog) Or Differs(sp.dz, std.dz) _
        Or Differs(sp.hN, std.hN) Or Differs(sp.dw, std.dw) Or Differs(sp.cPin, std.cPin) _
        Or gOpt.ThreadLen > 0 Or gOpt.TipChamferSize > 0 _
        Or Differs(gOpt.TopDiaFactor, 0.95) Or Differs(gOpt.ChamferAngle, 30)
End Function

Private Function Differs(ByVal a As Double, ByVal b As Double) As Boolean
    Differs = Abs(a - b) > 0.0005
End Function

' Checks a set of values before anything is modelled. Returns the first
' problem found, or "" if it can be built.
Private Function ValidateSpec(ByVal t As Integer, sp As FSpec, ByVal L As Double) As String
    Dim m As String, f As String, s3 As Double
    f = Fam(t)
    s3 = Sqr(3)
    If NeedsLength(t) Then Chk m, L <= 0, "Enter a length."
    If HasThread(t) Then Chk m, sp.P <= 0 Or sp.P >= sp.d / 2, "Pitch " & Fmt(sp.P) & " doesn't suit " & sp.Size & "."

    Select Case f
        Case "hex", "flange"
            Chk m, sp.s <= sp.d, "Head across flats must be larger than the diameter."
            If f = "flange" Then
                Chk m, sp.dc <= sp.s, "Flange diameter must be larger than the across flats."
                Chk m, sp.c >= sp.k, "Flange thickness must be less than the head height."
            End If
        Case "shcs", "button", "csk"
            Chk m, sp.dk <= sp.d, "Head diameter must be larger than the screw diameter."
            Chk m, sp.tSock >= sp.kSh, "Socket depth must be less than the head height."
            Chk m, sp.sSock / s3 >= sp.dk / 2 * 0.9, "Socket is too big for the head."
            If t = FT_CSK Then Chk m, L <= sp.kSh + 2 * sp.P, _
                "Countersunk length is overall - it must be well over the head height (" & Fmt(sp.kSh) & " mm)."
            If t = FT_BUTTON_COLLAR Then
                Chk m, sp.dc <= sp.dk, "Collar diameter must be larger than the head."
                Chk m, sp.c >= sp.kSh * 0.5, "Collar is too thick for the head height."
            End If
            If t = FT_SHCS And gOpt.HeadChamfer Then
                Chk m, 0.7 * sp.sSock >= sp.dk / 2 - 0.08 * sp.dk, "Socket is too big for the head finish (socket chamfer + round)."
            End If
        Case "set"
            Chk m, sp.sSock / s3 >= sp.d / 2 * 0.9, "Socket is too big for the diameter."
            Chk m, sp.tSock + PointLength(t, sp) + 0.5 >= L, _
                "Too short: the socket (" & Fmt(sp.tSock) & ") and point (" & Fmt(PointLength(t, sp)) & ") don't fit in " & FmtLen(L) & " mm."
            If t = FT_SET_FLAT Or t = FT_SET_DOG Then Chk m, sp.dp >= sp.d, "Point diameter must be smaller than the thread."
            If t = FT_SET_CUP Then Chk m, sp.dz >= sp.d, "Cup diameter must be smaller than the thread."
        Case "nut", "nutflange", "nyloc"
            Chk m, sp.s <= sp.d * 1.2, "Nut across flats is too small for the thread."
            Chk m, sp.m <= 2 * sp.P, "Nut height is too small for the pitch."
            If f = "nutflange" Then
                Chk m, sp.dc <= sp.s, "Flange diameter must be larger than the across flats."
                Chk m, sp.c >= sp.m / 2, "Flange thickness must be less than half the nut height."
            End If
            If f = "nyloc" Then
                Chk m, sp.hN <= sp.m + 0.5, "Overall height must be more than the hex height."
                Chk m, 0.42 * sp.s <= 0.55 * sp.d + 0.3, "Across flats is too small for the nylon collar."
            End If
            If gOpt.WasherFace And InStr(OptFlags(t), " WF ") > 0 Then
                Chk m, sp.dw <= sp.d * 1.1 Or sp.dw >= sp.s, "Washer face diameter must be between 1.1 d and s."
            End If
        Case "washer"
            Chk m, sp.wd2 <= sp.wd1, "Outside diameter must be larger than the inside."
        Case "pin"
            Chk m, sp.cPin >= sp.d / 2, "End chamfer is too big for the diameter."
            Chk m, 2 * sp.cPin + 1 >= L, "Pin is too short for its end chamfers."
    End Select

    If IsHeadedScrew(t) And gOpt.TipChamfer Then Chk m, TipChamfer(sp) >= sp.d / 2, "Tip chamfer is too big for the diameter."
    If (IsHexHead(t) And gOpt.HeadChamfer) Or (IsNut(t) And gOpt.NutChamfer) Then
        Chk m, gOpt.TopDiaFactor * sp.s / 2 <= sp.d / 2, "Hex chamfer face diameter is smaller than the thread."
        Chk m, gOpt.TopDiaFactor >= 2 / s3, "Hex chamfer face is past the hex corners (factor must be under 1.15)."
        Chk m, gOpt.ChamferAngle <= 0 Or gOpt.ChamferAngle >= 90, "Hex chamfer angle must be between 0 and 90 deg."
        If f = "nyloc" Then Chk m, gOpt.TopDiaFactor * sp.s / 2 - 0.2 <= 0.42 * sp.s, "Hex chamfer would cut into the nylon collar."
    End If
    ValidateSpec = m
End Function

' Records the first problem only
Private Sub Chk(msg As String, ByVal bad As Boolean, ByVal text As String)
    If msg = "" And bad Then msg = text
End Sub

'===============================================================================
' Dimension fields (shared by the form and the prompts)
'===============================================================================
' Editable values for a type: table dimensions, then thread length, tip
' chamfer and hex chamfer where they apply.
Private Function DimKeys(ByVal t As Integer) As Variant
    Dim k As String
    Select Case t
        Case FT_HEX_SCREW To FT_HEX_BOLT_C: k = "s k"
        Case FT_FLANGE_BOLT: k = "s k dc c"
        Case FT_SHCS, FT_BUTTON: k = "dk kSh sSock tSock"
        Case FT_BUTTON_COLLAR: k = "dk kSh sSock tSock dc c"
        Case FT_CSK: k = "dk sSock tSock"
        Case FT_SET_FLAT: k = "sSock tSock dp"
        Case FT_SET_CONE: k = "sSock tSock"
        Case FT_SET_DOG: k = "sSock tSock dp zDog"
        Case FT_SET_CUP: k = "sSock tSock dz"
        Case FT_NUT, FT_NUT_HIGH, FT_NUT_C: k = "s m dw"
        Case FT_NUT_THIN: k = "s m"
        Case FT_NUT_FLANGE: k = "s m dc c"
        Case FT_NUT_NYLOC: k = "s m hN"
        Case FT_WASHER To FT_WASHER_XL: k = "wd1 wd2 wh"
        Case Else: k = "cPin"
    End Select
    If IsHeadedScrew(t) Then k = k & " thr tip"
    If IsHexHead(t) Or IsNut(t) Then k = k & " hexf hexa"
    DimKeys = Split(k, " ")
End Function

Private Function DimLabel(ByVal t As Integer, ByVal key As String) As String
    Select Case key
        Case "s": DimLabel = IIf(IsNut(t), "Nut", "Head") & " across flats s (mm)"
        Case "k": DimLabel = "Head height k (mm)"
        Case "m": DimLabel = IIf(t = FT_NUT_NYLOC, "Hex height m (mm)", "Nut height m (mm)")
        Case "dk": DimLabel = "Head diameter dk (mm)"
        Case "kSh": DimLabel = "Head height k (mm)"
        Case "sSock": DimLabel = "Hex socket size s (mm)"
        Case "tSock": DimLabel = "Socket depth t (mm)"
        Case "dc": DimLabel = IIf(t = FT_BUTTON_COLLAR, "Collar diameter (mm)", "Flange diameter dc (mm)")
        Case "c": DimLabel = IIf(t = FT_BUTTON_COLLAR, "Collar height (mm)", "Flange thickness c (mm)")
        Case "dp": DimLabel = "Point diameter dp (mm)"
        Case "zDog": DimLabel = "Dog point length z (mm)"
        Case "dz": DimLabel = "Cup diameter dz (mm)"
        Case "hN": DimLabel = "Overall height h (mm)"
        Case "dw": DimLabel = "Washer face dia dw (mm)"
        Case "wd1": DimLabel = "Inside diameter d1 (mm)"
        Case "wd2": DimLabel = "Outside diameter d2 (mm)"
        Case "wh": DimLabel = "Thickness h (mm)"
        Case "cPin": DimLabel = "End chamfer c (mm)"
        Case "thr": DimLabel = "Thread length from tip (mm)"
        Case "tip": DimLabel = "Tip chamfer, 45 deg (mm)"
        Case "hexf": DimLabel = "Hex chamfer face dia / s"
        Case "hexa": DimLabel = "Hex chamfer angle (deg)"
    End Select
End Function

Private Function GetDimVal(ByVal t As Integer, sp As FSpec, ByVal L As Double, ByVal key As String) As Double
    Select Case key
        Case "s": GetDimVal = sp.s
        Case "k": GetDimVal = sp.k
        Case "m": GetDimVal = sp.m
        Case "dk": GetDimVal = sp.dk
        Case "kSh": GetDimVal = sp.kSh
        Case "sSock": GetDimVal = sp.sSock
        Case "tSock": GetDimVal = sp.tSock
        Case "dc": GetDimVal = sp.dc
        Case "c": GetDimVal = sp.c
        Case "dp": GetDimVal = sp.dp
        Case "zDog": GetDimVal = sp.zDog
        Case "dz": GetDimVal = sp.dz
        Case "hN": GetDimVal = sp.hN
        Case "dw": GetDimVal = sp.dw
        Case "wd1": GetDimVal = sp.wd1
        Case "wd2": GetDimVal = sp.wd2
        Case "wh": GetDimVal = sp.wh
        Case "cPin": GetDimVal = sp.cPin
        Case "thr": GetDimVal = ThreadLength(t, sp, L)
        Case "tip": GetDimVal = TipChamfer(sp)
        Case "hexf": GetDimVal = gOpt.TopDiaFactor
        Case "hexa": GetDimVal = gOpt.ChamferAngle
    End Select
End Function

Private Sub SetDimVal(ByVal t As Integer, sp As FSpec, ByVal L As Double, ByVal key As String, ByVal v As Double)
    Dim autoV As Double
    If v <= 0 Then Exit Sub
    Select Case key
        Case "s": sp.s = v
        Case "k": sp.k = v
        Case "m": sp.m = v
        Case "dk"
            sp.dk = v
            If t = FT_CSK Then sp.kSh = (sp.dk - sp.d) / 2     ' 90 deg head: height follows dk
        Case "kSh": sp.kSh = v
        Case "sSock": sp.sSock = v
        Case "tSock": sp.tSock = v
        Case "dc": sp.dc = v
        Case "c": sp.c = v
        Case "dp": sp.dp = v
        Case "zDog": sp.zDog = v
        Case "dz": sp.dz = v
        Case "hN": sp.hN = v
        Case "dw": sp.dw = v
        Case "wd1": sp.wd1 = v
        Case "wd2": sp.wd2 = v
        Case "wh": sp.wh = v
        Case "cPin": sp.cPin = v
        Case "thr"
            autoV = AutoThreadLength(t, sp, L)
            If Abs(v - autoV) > 0.0001 Then gOpt.ThreadLen = v Else gOpt.ThreadLen = 0
        Case "tip"
            autoV = AutoTipChamfer(sp)
            If Abs(v - autoV) > 0.0001 Then gOpt.TipChamferSize = v Else gOpt.TipChamferSize = 0
        Case "hexf": gOpt.TopDiaFactor = v
        Case "hexa": gOpt.ChamferAngle = v
    End Select
End Sub

'===============================================================================
' Public interface used by FastenerForm
'===============================================================================
Public Function FG_TypeCount() As Integer
    FG_TypeCount = FT_LAST
End Function

Public Function FG_TypeLabel(ByVal t As Integer) As String
    FG_TypeLabel = FtName(t) & "  (" & CoarseStd(t) & IIf(FineStd(t) <> "-", " / " & Mid(FineStd(t), 5), "") & ")"
End Function

Public Function FG_Sizes(ByVal t As Integer) As Variant
    FG_Sizes = SizeList(t)
End Function

Public Function FG_Flags(ByVal t As Integer) As String
    FG_Flags = OptFlags(t)
End Function


' The next pitch in the ISO 261 series: steps = -1 one coarser, +1 one finer.
' 0 if there is none.
Private Function PitchStep(ByVal p As Double, ByVal steps As Integer) As Double
    Dim ser As Variant, i As Integer
    ser = Split(PITCH_SERIES, " ")
    For i = 0 To UBound(ser)
        If Abs(Val(ser(i)) - p) < 0.000001 Then
            If i + steps >= 0 And i + steps <= UBound(ser) Then PitchStep = Val(ser(i + steps))
            Exit Function
        End If
    Next i
End Function

' Pitch choices: one step coarser than standard (non-standard), coarse,
' the standard fine pitches, then one step finer than the finest (non-standard)
Public Function FG_Pitches(ByVal t As Integer, ByVal size As String) As Variant
    Dim sp As FSpec, out As String, f As Variant, fine As Variant, finest As Double, p As Double
    If Not HasThread(t) Then FG_Pitches = Array(): Exit Function
    If Not GetSpec(t, size, sp) Then FG_Pitches = Array(): Exit Function

    p = PitchStep(sp.PStd, -1)
    If p > 0 And p < sp.d / 2 Then out = Fmt(p) & " (non-standard)|"
    out = out & Fmt(sp.PStd) & " (coarse)"
    finest = sp.PStd
    If FineStd(t) <> "-" And FinePitches(size) <> "" Then
        fine = Split(FinePitches(size), " or ")
        For Each f In fine
            out = out & "|" & Fmt(Val(f)) & " (fine)"
            If Val(f) < finest Then finest = Val(f)
        Next f
    End If
    p = PitchStep(finest, 1)
    If p > 0 Then out = out & "|" & Fmt(p) & " (non-standard)"
    FG_Pitches = Split(out, "|")
End Function

Public Function FG_Lengths(ByVal t As Integer, ByVal size As String) As Variant
    Dim sp As FSpec, out As String, v As Variant, lens As Variant
    If Not NeedsLength(t) Then FG_Lengths = Array(): Exit Function
    If Not GetSpec(t, size, sp) Then FG_Lengths = Array(): Exit Function
    lens = StdLengths()
    For Each v In lens
        If v >= MinLength(t, sp) And v <= MaxLength(t, sp) Then out = out & IIf(out = "", "", " ") & v
    Next v
    FG_Lengths = Split(out, " ")
End Function

Public Function FG_DefaultLength(ByVal t As Integer, ByVal size As String) As Double
    Dim sp As FSpec
    If GetSpec(t, size, sp) Then FG_DefaultLength = DefaultLength(t, sp)
End Function

Public Function FG_DimKeys(ByVal t As Integer) As Variant
    FG_DimKeys = DimKeys(t)
End Function

Public Function FG_DimLabel(ByVal t As Integer, ByVal key As String) As String
    FG_DimLabel = DimLabel(t, key)
End Function

' Standard value of a field for this type, size, pitch and length
Public Function FG_DimValue(ByVal t As Integer, ByVal size As String, ByVal pitch As Double, _
                            ByVal L As Double, ByVal key As String) As Double
    Dim sp As FSpec, keep As FOpts
    If Not GetSpec(t, size, sp) Then Exit Function
    If pitch > 0 And HasThread(t) Then sp.P = pitch
    keep = gOpt
    SetDefaultOptions
    FG_DimValue = GetDimVal(t, sp, L, key)
    gOpt = keep
End Function

Public Function FG_IsCountersunk(ByVal t As Integer) As Boolean
    FG_IsCountersunk = (t = FT_CSK)
End Function

' One-line summary: standard and file name, or a problem to fix
Public Function FG_Preview(ch As Variant) As String
    Dim t As Integer, sp As FSpec, L As Double, keep As FOpts, msg As String
    keep = gOpt
    If Not ApplyChoice(ch, t, sp, L) Then
        FG_Preview = "Choose a size"
    ElseIf Not TemplateInChoiceOK(ch) Then
        FG_Preview = "Check: part template not found (or not a .prtdot file)"
    ElseIf ch(4) = 2 Then
        FG_Preview = "Batch: every size of " & CoarseStd(t) & _
            IIf(gBatchFine And FineStd(t) <> "-", " + " & FineStd(t) & " fine pitches", "") & _
            IIf(NeedsLength(t), " in its standard lengths", "") & ", grade " & EffGrade(t) & _
            IIf(gOverwrite, " - existing files replaced", " - existing files skipped")
    Else
        gOpt.Custom = IsCustom(t, sp, L)
        msg = ValidateSpec(t, sp, L)
        If msg <> "" Then
            FG_Preview = "Check: " & msg
        Else
            FG_Preview = IIf(gOpt.Custom, "Custom (based on " & StandardName(t, sp) & ")", StandardName(t, sp)) & _
                         "     File: " & FileStem(t, sp, L) & ".SLDPRT"
        End If
    End If
    gOpt = keep
End Function

' "" = OK; "?SHORT|<message>" = bolt too short (form offers to switch type);
' anything else = problem to show
Public Function FG_Check(ch As Variant) As String
    Dim t As Integer, sp As FSpec, L As Double, keep As FOpts, msg As String
    keep = gOpt
    If Not ApplyChoice(ch, t, sp, L) Then
        msg = "That size isn't available for this type."
    ElseIf Not TemplateInChoiceOK(ch) Then
        msg = "The part template wasn't found, or isn't a .prtdot file:" & vbCrLf & ch(16)
    ElseIf ch(4) = 2 Then
        If Not FolderOK(CStr(ch(5))) Then msg = "Choose an existing output folder for the batch."
    Else
        msg = ValidateSpec(t, sp, L)
        If msg = "" And UBound(ch) >= 17 Then
            If ch(17) And Not FolderOK(CStr(ch(5))) Then msg = "The output folder doesn't exist (or untick 'Offer to save')."
        End If
        If msg = "" And BoltTooShort(t, sp, L) Then
            msg = "?SHORT|" & sp.Size & " x " & L & " is too short for a partially threaded " & _
                  StandardName(t, sp) & " bolt (thread length b = " & BoltThreadB(sp, L) & " mm)." & _
                  vbCrLf & vbCrLf & "Build it as a fully threaded " & StandardName(ScrewForBolt(t), sp) & " screw instead?"
        End If
    End If
    gOpt = keep
    FG_Check = msg
End Function

Public Function FG_ScrewForBolt(ByVal t As Integer) As Integer
    FG_ScrewForBolt = ScrewForBolt(t)
End Function

Public Sub FG_Submit(ch As Variant)
    gChoice = ch
    gSubmitted = True
End Sub

' Template typed in the window is usable (or left blank = use the default)
Private Function TemplateInChoiceOK(ch As Variant) As Boolean
    Dim tpl As String
    TemplateInChoiceOK = True
    If UBound(ch) < 16 Then Exit Function
    tpl = Trim(Replace(CStr(ch(16)), """", ""))
    If tpl <> "" Then TemplateInChoiceOK = TemplateOK(tpl)
End Function

' Template to show in the window: the saved one, else the SOLIDWORKS default
Public Function FG_Template() As String
    FG_Template = GetSetting("FastenerGenerator", "Paths", "Template", "")
    If FG_Template = "" Then FG_Template = swApp.GetUserPreferenceStringValue(8)
End Function

Public Sub FG_SaveTemplate(ByVal tpl As String)
    tpl = Trim(Replace(tpl, """", ""))
    If TemplateOK(tpl) Then SaveSetting "FastenerGenerator", "Paths", "Template", tpl
End Sub

Public Function FG_DefaultMaterial() As String
    FG_DefaultMaterial = MATERIAL_NAME
End Function

Public Function FG_Grades(ByVal t As Integer) As Variant
    FG_Grades = GradeList(t)
End Function

Public Function FG_DefaultGrade(ByVal t As Integer) As String
    FG_DefaultGrade = DefaultGrade(t)
End Function

Public Function FG_GradeMaterial(ByVal g As String) As String
    FG_GradeMaterial = GradeMaterial(g)
End Function

'===============================================================================
' Preview: builds the real part from the window's settings into a scratch
' part and takes a picture of it for the window. If Build is pressed with the
' same settings, that part is kept rather than built again.
'===============================================================================
' Builds (or rebuilds) the preview part. Returns "OK|<info>" and sets imgPath
' to the picture, or returns the problem to show.
Public Function FG_PreviewBuild(ch As Variant, ByVal view As Integer, imgPath As String) As String
    Dim t As Integer, sp As FSpec, L As Double, keep As FOpts, msg As String, t0 As Single
    Dim errText As String, info As String
    imgPath = ""
    keep = gOpt
    If Not ApplyChoice(ch, t, sp, L) Then FG_PreviewBuild = "Choose a size.": GoTo done
    If Not TemplateInChoiceOK(ch) Then FG_PreviewBuild = "Part template not found (or not a .prtdot file).": GoTo done
    gOpt.Custom = IsCustom(t, sp, L)
    msg = ValidateSpec(t, sp, L)
    If msg = "" And BoltTooShort(t, sp, L) Then msg = sp.Size & " x " & L & " is too short for a partially threaded bolt " & _
        "(thread length b = " & BoltThreadB(sp, L) & " mm) - use the fully threaded screw."
    If msg <> "" Then FG_PreviewBuild = msg: GoTo done

    FG_ClosePreview
    t0 = Timer
    gMatWarn = ""
    On Error GoTo fail
    Set gPrev = BuildFastener(t, sp, L)
    gPrevSig = ChoiceSig(ch)
    imgPath = SnapPreview(view)
    On Error GoTo 0
    info = IIf(gOpt.Custom, "Custom (based on " & StandardName(t, sp) & ")", StandardName(t, sp)) & vbCrLf & _
           Description(t, sp, L) & vbCrLf & PartMassText() & "Built in " & Format(Timer - t0, "0.0") & " s" & _
           IIf(gMatWarn <> "", vbCrLf & "Material not found in the library - check the name.", "")
    FG_PreviewBuild = "OK|" & info
    GoTo done
fail:
    errText = "Error " & Err.Number & ": " & Err.Description
    On Error Resume Next
    FG_ClosePreview
    FG_PreviewBuild = "Preview failed at step: " & gStep & " - " & errText
done:
    gOpt = keep
End Function

' New picture of the preview part from another direction ("" = no preview)
Public Function FG_PreviewView(ByVal view As Integer) As String
    If PreviewAlive() Then FG_PreviewView = SnapPreview(view)
End Function

' True when there is a preview part and it was built with these settings
Public Function FG_PreviewIsCurrent(ch As Variant) As Boolean
    If PreviewAlive() Then FG_PreviewIsCurrent = (ChoiceSig(ch) = gPrevSig)
End Function

Public Function FG_HasPreview() As Boolean
    FG_HasPreview = PreviewAlive()
End Function

' Closes the preview part without saving
Public Sub FG_ClosePreview()
    On Error Resume Next
    If Not gPrev Is Nothing Then swApp.CloseDoc gPrev.GetTitle
    Set gPrev = Nothing
    gPrevSig = ""
End Sub

' The preview part is still open (you may have closed it yourself)
Private Function PreviewAlive() As Boolean
    Dim ttl As String
    If gPrev Is Nothing Then Exit Function
    On Error Resume Next
    ttl = gPrev.GetTitle
    If Err.Number <> 0 Or ttl = "" Then
        Set gPrev = Nothing: gPrevSig = ""
    Else
        PreviewAlive = Not (swApp.GetOpenDocumentByName(ttl) Is Nothing)
        If Not PreviewAlive Then Set gPrev = Nothing: gPrevSig = ""
    End If
End Function

' Everything in the choice that changes the part (not the folder, mode etc.)
Private Function ChoiceSig(ch As Variant) As String
    Dim i As Integer, k As Variant, s As String
    For Each k In Array(0, 1, 2, 3, 6, 7, 8, 9, 10, 11, 12, 13, 18)
        If k <= UBound(ch) Then s = s & "|" & CStr(ch(k))
    Next k
    If IsArray(ch(14)) Then
        If UBound(ch(14)) >= 0 Then s = s & "|" & Join(ch(14), ",")
    End If
    If IsArray(ch(15)) Then
        For i = LBound(ch(15)) To UBound(ch(15))
            s = s & "|" & Fmt(CDbl(ch(15)(i)))
        Next i
    End If
    If UBound(ch) >= 16 Then s = s & "|" & Trim(CStr(ch(16)))
    ChoiceSig = s
End Function

' Views: 0 isometric, 1 trimetric, 2 side (along the fastener), 3 end (head on)
Private Function SnapPreview(ByVal view As Integer) As String
    Dim path As String
    If gPrev Is Nothing Then Exit Function
    gStep = "preview picture"
    swApp.ActivateDoc3 gPrev.GetTitle, False, 0, 0
    Select Case view
        Case 1: gPrev.ShowNamedView2 "*Trimetric", 8
        Case 2: gPrev.ShowNamedView2 "*Right", 4
        Case 3: gPrev.ShowNamedView2 "*Front", 1
        Case Else: gPrev.ShowNamedView2 "*Isometric", 7
    End Select
    gPrev.ViewZoomtofit2
    gPrev.GraphicsRedraw2
    gPrevImg = gPrevImg + 1
    path = Environ("TEMP") & "\FastenerPreview" & (gPrevImg Mod 2) & ".bmp"
    On Error Resume Next
    Kill path
    On Error GoTo 0
    If gPrev.SaveBMP(path, 600, 600) Then
        If FileExists(path) Then SnapPreview = path
    End If
End Function

' "Mass 12.3 g" from the part's material, or ""
Private Function PartMassText() As String
    Dim mp As Object, m As Double
    On Error Resume Next
    Set mp = gPrev.Extension.CreateMassProperty
    If Not mp Is Nothing Then m = mp.Mass
    If m > 0 Then PartMassText = "Mass " & Replace(Format(m * 1000, IIf(m < 0.01, "0.00", "0.0")), ",", ".") & " g" & vbCrLf
End Function

'===============================================================================
' Single part: build, then save with the standard name
'   saveFolder missing -> ask for a folder (prompt menus)
'   saveFolder ""      -> leave the part open, unsaved
'   saveFolder path    -> asks whether to save there (and before overwriting)
'===============================================================================
Private Sub BuildSingle(ByVal t As Integer, sp As FSpec, ByVal L As Double, Optional ByVal saveFolder As Variant)
    Dim model As Object, folder As String, path As String, errs As Long, warns As Long
    Dim errText As String, savedAs As String
    On Error GoTo fail
    If Not gUseModel Is Nothing Then
        Set model = gUseModel                     ' the preview part, already built
        Set gUseModel = Nothing
        swApp.ActivateDoc3 model.GetTitle, False, 0, 0
    Else
        gMatWarn = ""
        Set model = BuildFastener(t, sp, L)
    End If
    model.ShowNamedView2 "*Isometric", 7
    model.ViewZoomtofit2
    If gMatWarn <> "" Then MsgBox gMatWarn, vbExclamation, APP_TITLE

    gStep = "save"
    If IsMissing(saveFolder) Then
        folder = InputBox("Save as " & FileStem(t, sp, L) & ".SLDPRT in folder:" & vbCrLf & _
            "(Cancel = leave unsaved)", APP_TITLE, _
            GetSetting("FastenerGenerator", "Paths", "SingleFolder", "C:\Fasteners"))
    Else
        folder = CStr(saveFolder)
    End If
    folder = Trim(Replace(folder, Chr(34), ""))
    If folder = "" Then Exit Sub
    If Right(folder, 1) <> "\" Then folder = folder & "\"
    If Not FolderOK(folder) Then
        MsgBox "Folder not found: " & folder & vbCrLf & "Part left open unsaved.", vbExclamation, APP_TITLE
        Exit Sub
    End If
    SaveSetting "FastenerGenerator", "Paths", "SingleFolder", folder

    path = folder & FileStem(t, sp, L) & ".SLDPRT"
    If FileExists(path) Then
        If FileReadOnly(path) Then
            MsgBox FileStem(t, sp, L) & ".SLDPRT in" & vbCrLf & folder & vbCrLf & _
                   "is read-only (checked in to a PDM vault?). Part left open unsaved.", vbExclamation, APP_TITLE
            Exit Sub
        End If
        If IsOpenDoc(path) Then
            MsgBox FileStem(t, sp, L) & ".SLDPRT is already open in SOLIDWORKS - close it to replace it." & _
                   vbCrLf & "The new part is left open unsaved.", vbExclamation, APP_TITLE
            Exit Sub
        End If
        If MsgBox(FileStem(t, sp, L) & ".SLDPRT already exists in" & vbCrLf & folder & vbCrLf & "Overwrite it?" & _
                  vbCrLf & vbCrLf & "(No = leave the new part open, unsaved)", _
                  vbYesNo + vbQuestion + vbDefaultButton2, APP_TITLE) = vbNo Then Exit Sub
    ElseIf Not IsMissing(saveFolder) Then
        ' Never saves on its own: you decide
        If MsgBox("Save " & FileStem(t, sp, L) & ".SLDPRT in" & vbCrLf & folder & "?" & vbCrLf & vbCrLf & _
                  "(No = leave it open, unsaved)", vbYesNo + vbQuestion, APP_TITLE) = vbNo Then Exit Sub
    End If
    If Not model.Extension.SaveAs(path, 0, 1, Nothing, errs, warns) Then
        MsgBox "Save failed (error code " & errs & ")." & vbCrLf & path & vbCrLf & _
               "If the folder is in a PDM vault, check the file isn't checked out to someone else.", vbExclamation, APP_TITLE
    Else
        SetMaterialLink model
    End If
    Exit Sub
fail:
    errText = "Error " & Err.Number & ": " & Err.Description     ' before On Error clears it
    On Error Resume Next
    If Not model Is Nothing Then savedAs = model.GetPathName
    MsgBox "Failed at step: " & gStep & vbCrLf & vbCrLf & errText & vbCrLf & vbCrLf & _
        IIf(savedAs <> "", "The part was saved as:" & vbCrLf & savedAs, _
            "The part is left open so you can see where it stopped."), vbCritical, APP_TITLE
End Sub

'===============================================================================
' Batch library
'===============================================================================
Private Sub RunBatch(ByVal t As Integer, ByVal folder As String)
    Dim sizes As Variant, lengths As Variant, pitches As Variant, i As Long, j As Long, k As Long
    Dim sp As FSpec, nOK As Long, nSkip As Long, nFail As Long, nBad As Long, nRep As Long, nRO As Long
    If Right(folder, 1) <> "\" Then folder = folder & "\"
    sizes = SizeList(t)
    lengths = StdLengths()
    gFirstErr = "": gMatWarn = ""
    gOpt.Custom = False
    gOpt.ThreadLen = 0: gOpt.TipChamferSize = 0
    gOpt.TopDiaFactor = 0.95: gOpt.ChamferAngle = 30

    For i = LBound(sizes) To UBound(sizes)
        GetSpec t, CStr(sizes(i)), sp
        pitches = BatchPitches(t, sp)
        For k = LBound(pitches) To UBound(pitches)
            sp.P = pitches(k)
            If NeedsLength(t) Then
                For j = LBound(lengths) To UBound(lengths)
                    If lengths(j) >= MinLength(t, sp) And lengths(j) <= MaxLength(t, sp) Then
                        TallyResult BuildAndSave(t, sp, CDbl(lengths(j)), folder), nOK, nSkip, nFail, nBad, nRep, nRO
                    End If
                Next j
            Else
                TallyResult BuildAndSave(t, sp, 0, folder), nOK, nSkip, nFail, nBad, nRep, nRO
            End If
        Next k
    Next i

    MsgBox "Batch complete." & vbCrLf & _
        "Created: " & nOK & vbCrLf & _
        IIf(gOverwrite, "Replaced: " & nRep & vbCrLf & _
            "Not replaced (file is read-only - checked in to PDM?): " & nRO & vbCrLf, _
            "Skipped (already exist): " & nSkip & vbCrLf) & _
        "Skipped (size / length combination not valid): " & nBad & vbCrLf & _
        "Failed: " & nFail & _
        IIf(gFirstErr <> "", vbCrLf & vbCrLf & "First failure:" & vbCrLf & gFirstErr, "") & _
        IIf(gMatWarn <> "", vbCrLf & vbCrLf & gMatWarn, ""), _
        IIf(nFail > 0 Or nRO > 0, vbExclamation, vbInformation), APP_TITLE
End Sub

' Pitches to build for one size: coarse, plus the standard fine pitches
' when that option is on and the type has a fine-pitch standard
Private Function BatchPitches(ByVal t As Integer, sp As FSpec) As Variant
    Dim p() As Double, fine As Variant, n As Integer, i As Integer
    ReDim p(0)
    p(0) = sp.PStd
    If gBatchFine And HasThread(t) And FineStd(t) <> "-" And FinePitches(sp.Size) <> "" Then
        fine = Split(FinePitches(sp.Size), " or ")
        For i = LBound(fine) To UBound(fine)
            n = UBound(p) + 1
            ReDim Preserve p(n)
            p(n) = Val(fine(i))
        Next i
    End If
    BatchPitches = p
End Function

' Returns 1 = created, 3 = replaced, 0 = skipped (exists), 2 = not a valid
' combination, 4 = not replaced (read-only), -1 = failed
Private Function BuildAndSave(ByVal t As Integer, sp As FSpec, ByVal L As Double, ByVal folder As String) As Integer
    Dim path As String, model As Object, errs As Long, warns As Long, existed As Boolean
    path = folder & FileStem(t, sp, L) & ".SLDPRT"
    existed = FileExists(path)
    If existed And Not gOverwrite Then BuildAndSave = 0: Exit Function
    If ValidateSpec(t, sp, L) <> "" Then BuildAndSave = 2: Exit Function
    If existed Then
        If FileReadOnly(path) Then BuildAndSave = 4: Exit Function
        If IsOpenDoc(path) Then
            gStep = "replace (the existing file is open in SOLIDWORKS - close it and run the batch again)"
            GoTo fail
        End If
    End If

    On Error GoTo fail
    gStep = "start"
    Set model = BuildFastener(t, sp, L)
    If model Is Nothing Then gStep = gStep & " (no part returned)": GoTo fail
    model.ShowNamedView2 "*Isometric", 7
    model.ViewZoomtofit2
    gStep = "save"
    If Not model.Extension.SaveAs(path, 0, 1, Nothing, errs, warns) Then
        gStep = "save (SaveAs error code " & errs & ", warning code " & warns & ")"
        GoTo fail
    End If
    SetMaterialLink model
    swApp.CloseDoc model.GetTitle
    BuildAndSave = IIf(existed, 3, 1)
    Exit Function
fail:
    If gFirstErr = "" Then
        gFirstErr = FileStem(t, sp, L) & vbCrLf & "Step: " & gStep
        If Err.Number <> 0 Then gFirstErr = gFirstErr & vbCrLf & "Error " & Err.Number & ": " & Err.Description
    End If
    On Error Resume Next
    If Not model Is Nothing Then swApp.CloseDoc model.GetTitle
    BuildAndSave = -1
End Function

Private Sub TallyResult(ByVal r As Integer, nOK As Long, nSkip As Long, nFail As Long, nBad As Long, _
                        nRep As Long, nRO As Long)
    Select Case r
        Case 1: nOK = nOK + 1
        Case 3: nRep = nRep + 1
        Case 0: nSkip = nSkip + 1
        Case 2: nBad = nBad + 1
        Case 4: nRO = nRO + 1
        Case Else: nFail = nFail + 1
    End Select
End Sub

'===============================================================================
' Geometry
'===============================================================================
Private Function BuildFastener(ByVal t As Integer, sp As FSpec, ByVal L As Double) As Object
    Dim model As Object, tpl As String

    gStep = "new part from template"
    gSide = 0: gTipDir = 0
    Set gInsertFeat = Nothing
    tpl = GetPartTemplate()
    If tpl = "" Then Err.Raise vbObjectError + 510, , "No part template chosen"
    Set model = swApp.NewDocument(tpl, 0, 0, 0)
    If model Is Nothing Then
        gTemplate = ""
        Err.Raise vbObjectError + 511, , "SolidWorks could not create a part from template:" & vbCrLf & tpl
    End If

    Select Case Fam(t)
        Case "hex", "flange", "shcs", "csk", "button": BuildHeadedScrew model, t, sp, L
        Case "set": BuildSetScrew model, t, sp, L
        Case "nut", "nutflange", "nyloc": BuildNut model, t, sp
        Case "washer": BuildWasher model, t, sp
        Case "pin": BuildPin model, sp, L
    End Select

    model.ClearSelection2 True
    AddMateReference model, t, sp, L
    gStep = "custom properties"
    ApplyProperties model, t, sp, L
    model.ForceRebuild3 False
    Set BuildFastener = model
End Function

' Hex, flange, socket head, countersunk and button head screws:
' shank -> thread -> tip chamfer -> head -> head finishing
Private Sub BuildHeadedScrew(model As Object, ByVal t As Integer, sp As FSpec, ByVal L As Double)
    Dim front As Object, sm As Object, sh As Double, hd As Double
    Set front = GetBasePlane(model, 1)
    Set sm = model.SketchManager
    sh = ShankLen(t, sp, L)

    StartSketch model, front
    sm.CreateCircleByRadius 0, 0, 0, sp.d / 2 * MM
    ExtrudeLast model, sh * MM, True
    gTipDir = DirOfFarCircle(model, sp.d / 2)
    EnsureSide model, gTipDir * sh / 2, sp.d / 4

    AddShankFinish model, t, sp, L

    hd = -gTipDir                                  ' head grows this way
    Select Case Fam(t)
        Case "hex", "flange"
            StartSketch model, front
            DrawHex model, sp.s * MM
            ExtrudeLast model, sp.k * MM, False
            If Fam(t) = "flange" Then
                StartSketch model, front
                sm.CreateCircleByRadius 0, 0, 0, sp.dc / 2 * MM
                ExtrudeLast model, sp.c * MM, False
            End If
            If gOpt.HeadChamfer Then
                FaceChamfer model, hd * sp.k, hd, gOpt.TopDiaFactor * sp.s / 2, sp.s / Sqr(3), _
                            gOpt.ChamferAngle, "Head Chamfer"
            End If

        Case "shcs", "csk", "button"
            If t = FT_BUTTON_COLLAR Then
                StartSketch model, front
                sm.CreateCircleByRadius 0, 0, 0, sp.dc / 2 * MM
                ExtrudeLast model, sp.c * MM, False
            End If
            ' Head cylinder with a through hex, then the hex filled from the
            ' bearing side so the socket is open at the top, depth tSock
            StartSketch model, front
            sm.CreateCircleByRadius 0, 0, 0, sp.dk / 2 * MM
            DrawHex model, sp.sSock * MM
            ExtrudeLast model, sp.kSh * MM, False
            StartSketch model, front
            DrawHex model, sp.sSock * MM
            ExtrudeLast model, (sp.kSh - sp.tSock) * MM, False

            If t = FT_CSK Then CskHeadCut model, sp, hd
            If Fam(t) = "button" Then DomeCut model, sp, hd, IIf(t = FT_BUTTON_COLLAR, sp.c, 0)
            If t = FT_SHCS And gOpt.HeadChamfer Then
                ' Socket mouth: 120 deg countersink just past the hex corners
                ConeSink model, hd * sp.kSh, hd, 0.7 * sp.sSock, 0.4 * sp.sSock, 60, "Socket Chamfer"
                ' Rounded top edge of the head
                RoundEdge model, hd * sp.kSh, hd, sp.dk / 2, 0.08 * sp.dk, True, "Head Round"
            End If
    End Select
End Sub

' Thread (modelled or cosmetic) and tip chamfer on a shank running from
' z = 0 (head end) to z = gTipDir * shank length
Private Sub AddShankFinish(model As Object, ByVal t As Integer, sp As FSpec, ByVal L As Double)
    Dim tipEdge As Object, headEdge As Object, headFace As Object
    Dim sh As Double, c As Double
    sh = ShankLen(t, sp, L)

    gStep = "find thread edges"
    Set tipEdge = FindCircularEdge(model, sp.d / 2, True)
    Set headEdge = FindCircularEdge(model, sp.d / 2, False)

    Select Case gOpt.ThreadMode
        Case 2
            Set headFace = PlanarFaceOn(headEdge)
            If headFace Is Nothing Then Err.Raise vbObjectError + 524, , "Could not find the end face of the shank"
            AddThreadFeature model, sp, True, sp.d, tipEdge, headFace, sh - ThreadLength(t, sp, L)
            If ThreadLength(t, sp, L) < sh - 0.01 Then ThreadRunout model, sp     ' partially threaded only
            If gOpt.TipChamfer Then ChamferEnd model, gTipDir * sh, gTipDir, sp.d / 2, TipChamfer(sp), "Tip Chamfer"
        Case 1
            If gOpt.TipChamfer Then
                ChamferEnd model, gTipDir * sh, gTipDir, sp.d / 2, TipChamfer(sp), "Tip Chamfer"
                c = TipChamfer(sp)
            End If
            AddCosmeticThread model, sp, FindCircularEdge(model, sp.d / 2, True), _
                ExtMinorDia(sp), ThreadLength(t, sp, L) - c, True
        Case Else
            If gOpt.TipChamfer Then ChamferEnd model, gTipDir * sh, gTipDir, sp.d / 2, TipChamfer(sp), "Tip Chamfer"
    End Select
End Sub

' Partially threaded screws and bolts: the Thread feature stops dead at a
' flat end face. Sketch on that face, convert its edges and cut along the
' face normal (the helix tangent) just far enough to leave the shank. The
' straight groove climbs out of the cylinder, so the thread fades out over
' about two pitches like a rolled thread runout, instead of ending in a step.
' A blind depth is used, not Up To Next: past the shank there is no "next"
' face, and on short shanks the cut could run on into the head.
' Never stops the build - if it can't be made the thread is left as it was.
Private Sub ThreadRunout(model As Object, sp As FSpec)
    Dim face As Object, sk As Object, feat As Object, depth As Double, rRoot As Double
    gStep = "thread runout"
    On Error GoTo skip
    Set face = ThreadEndFace(model, sp)
    If face Is Nothing Then Exit Sub
    rRoot = 0.95 * ExtMinorDia(sp) / 2
    depth = Sqr((sp.d / 2) ^ 2 - rRoot ^ 2) + 0.2          ' root climbs out of the major dia

    model.ClearSelection2 True
    face.Select4 False, Nothing
    model.SketchManager.InsertSketch True                  ' sketch on the end face
    model.ClearSelection2 True
    face.Select4 False, Nothing
    model.SketchManager.SketchUseEdge3 False, False        ' Convert Entities
    model.SketchManager.InsertSketch True
    Set sk = model.FeatureByPositionReverse(0)
    model.ClearSelection2 True
    sk.Select2 False, 0
    Set feat = model.FeatureManager.FeatureCut4(True, False, False, 0, 0, depth * MM, 0, _
        False, False, False, False, 0, 0, False, False, False, False, False, True, True, True, True, _
        False, 0, 0, False, False)
    If feat Is Nothing Then GoTo skip
    feat.Name = "Thread Runout"
    model.ClearSelection2 True
    Exit Sub
skip:
    On Error Resume Next
    If Not model.SketchManager.ActiveSketch Is Nothing Then model.SketchManager.InsertSketch True
    If feat Is Nothing And Not sk Is Nothing Then DeleteFeature model, sk
    model.ClearSelection2 True
End Sub

' The flat face where the modelled thread ends: a plane lying along the
' axis, inside the shank diameter, nearest the head end (z = 0)
Private Function ThreadEndFace(model As Object, sp As FSpec) As Object
    Dim bodies As Variant, faces As Variant, b As Long, i As Long, srf As Object, p As Variant, bx As Variant
    Dim lim As Double, zMid As Double, best As Double
    lim = (sp.d / 2 + 0.01) * MM
    best = 1E+30
    bodies = model.GetBodies2(0, False)
    If IsEmpty(bodies) Then Exit Function
    For b = LBound(bodies) To UBound(bodies)
        faces = bodies(b).GetFaces
        For i = LBound(faces) To UBound(faces)
            Set srf = faces(i).GetSurface
            If srf.IsPlane Then
                p = srf.PlaneParams                        ' normal xyz, point xyz
                If Abs(p(2)) < 0.5 Then                    ' not an end face square to the axis
                    bx = faces(i).GetBox
                    If Abs(bx(0)) <= lim And Abs(bx(1)) <= lim And Abs(bx(3)) <= lim And Abs(bx(4)) <= lim Then
                        zMid = Abs((bx(2) + bx(5)) / 2)
                        If zMid < best Then best = zMid: Set ThreadEndFace = faces(i)
                    End If
                End If
            End If
        Next i
    Next b
End Function

' 90 deg countersunk head: removes everything outside the cone from the
' shank diameter at the bearing plane to dk at the top
Private Sub CskHeadCut(model As Object, sp As FSpec, ByVal hd As Double)
    Dim k As Double, e As Double, rb As Double
    k = sp.kSh: e = 0.1: rb = sp.dk / 2 + 1
    RevolveProfile model, Array(0, hd * (k + e), hd * (k + e), 0), _
                          Array(sp.d / 2, sp.d / 2 + k + e, rb, rb), True, "Countersunk Head"
End Sub

' Button head dome: removes the material above a spherical cap from the
' rim (20% up the head) to the top centre
Private Sub DomeCut(model As Object, sp As FSpec, ByVal hd As Double, ByVal zBase As Double)
    Dim k As Double, e As Double, rb As Double, zRim As Double, h As Double
    Dim rs As Double, zc As Double, th As Double, zM As Double, rM As Double
    k = sp.kSh: e = 0.1: rb = sp.dk / 2 + 1
    zRim = zBase + 0.2 * (k - zBase)
    h = k - zRim
    rs = ((sp.dk / 2) ^ 2 + h ^ 2) / (2 * h)       ' sphere radius
    zc = k - rs                                    ' sphere centre on the axis
    th = Atn((sp.dk / 2) / (zRim - zc))            ' angle to the rim from the axis
    If th < 0 Then th = th + PI
    zM = zc + rs * Cos(th / 2): rM = rs * Sin(th / 2)
    ' A(top+e,0) B(top+e,rb) C(rim,rb) D(rim,dk/2) -arc-> E(top,0) -> A
    RevolveProfile model, Array(hd * (k + e), hd * (k + e), hd * zRim, hd * zRim, hd * k), _
                          Array(0, rb, rb, sp.dk / 2, 0), True, "Button Head", 3, hd * zM, rM
End Sub

' Set screws: body with the socket at the far end, thread, socket-end
' chamfer, then the point at the Front Plane end
Private Sub BuildSetScrew(model As Object, ByVal t As Integer, sp As FSpec, ByVal L As Double)
    Dim front As Object, sm As Object, o As Double, R As Double, e As Double, mg As Double
    Dim cS As Double, rr As Double, hr As Double, farEdge As Object, nearEdge As Object
    Set front = GetBasePlane(model, 1)
    Set sm = model.SketchManager
    R = sp.d / 2

    StartSketch model, front
    sm.CreateCircleByRadius 0, 0, 0, R * MM
    DrawHex model, sp.sSock * MM
    ExtrudeLast model, L * MM, True
    StartSketch model, front
    DrawHex model, sp.sSock * MM
    ExtrudeLast model, (L - sp.tSock) * MM, True
    gTipDir = DirOfFarCircle(model, R)
    EnsureSide model, gTipDir * L / 2, 0.35 * sp.d
    o = -gTipDir                                   ' out through the point end (z = 0)
    cS = TipChamfer(sp)

    If gOpt.ThreadMode = 2 Then
        gStep = "find thread edges"
        Set farEdge = FindCircularEdge(model, R, True)
        Set nearEdge = FindCircularEdge(model, R, False)
        AddThreadFeature model, sp, True, sp.d, farEdge, PlanarFaceOn(nearEdge), 0, sp.P
    End If

    ChamferEnd model, gTipDir * L, gTipDir, R, cS, "Socket End Chamfer"

    Select Case t
        Case FT_SET_FLAT
            ChamferEnd model, 0, o, R, (sp.d - sp.dp) / 2, "Flat Point"
        Case FT_SET_CONE
            ChamferEnd model, 0, o, R, 0.45 * sp.d, "Cone Point"
        Case FT_SET_DOG
            e = 0.1: mg = 1 + 0.5 * R
            RevolveProfile model, Array(o * e, -o * sp.zDog, -o * (sp.zDog + R + mg - sp.dp / 2), o * e), _
                                  Array(sp.dp / 2, sp.dp / 2, R + mg, R + mg), True, "Dog Point"
        Case FT_SET_CUP
            ChamferEnd model, 0, o, R, (sp.d - sp.dz) / 2, "Cup Point Bevel"
            e = 0.1: rr = 0.75 * sp.dz / 2: hr = 0.6 * rr
            RevolveProfile model, Array(o * e, o * e, -o * hr), Array(0, rr + e / 0.6, 0), True, "Cup Point"
    End Select

    If gOpt.ThreadMode = 1 Then
        AddCosmeticThread model, sp, FindCircularEdge(model, R, True), ExtMinorDia(sp), _
            L - cS - PointLength(t, sp), True
    End If
End Sub

Private Function PointLength(ByVal t As Integer, sp As FSpec) As Double
    Select Case t
        Case FT_SET_FLAT: PointLength = (sp.d - sp.dp) / 2
        Case FT_SET_CONE: PointLength = 0.45 * sp.d
        Case FT_SET_DOG: PointLength = sp.zDog + (sp.d - sp.dp) / 2
        Case FT_SET_CUP: PointLength = (sp.d - sp.dz) / 2
    End Select
End Function

' Nuts: an oversized blank (one pitch longer at each end) is threaded all the
' way through, then trimmed back to the nut height, so the thread is full
' depth from face to face. Then flange / collar, chamfers, washer face,
' countersinks (and for the Nyloc: collar fillets and the nylon insert).
Private Sub BuildNut(model As Object, ByVal t As Integer, sp As FSpec)
    Dim front As Object, sm As Object, rMin As Double, dirN As Double, rIn As Double
    Dim csDepth As Double, nCs As Integer, f As String, wf As Boolean, ext As Double, rb As Double
    Dim rOut As Double, rCb As Double, wall As Double, rf As Double
    Set front = GetBasePlane(model, 1)
    Set sm = model.SketchManager
    f = Fam(t)
    rMin = MinorDia(sp) / 2
    wf = gOpt.WasherFace And InStr(OptFlags(t), " WF ") > 0
    ext = IIf(gOpt.ThreadMode = 2, sp.P, 0)        ' blank overhang each end
    rOut = 0.42 * sp.s                             ' nyloc collar radius
    rCb = 0.55 * sp.d                              ' nyloc counterbore / insert outer radius

    ' --- Blank: hex with bore, nut height plus overhang ---
    StartSketch model, front
    DrawHex model, sp.s * MM
    sm.CreateCircleByRadius 0, 0, 0, rMin * MM
    ExtrudeLast model, (sp.m + ext) * MM, False
    gStep = "find nut bore edges"
    dirN = DirOfFarCircle(model, rMin)
    EnsureSide model, dirN * sp.m / 2, (rMin + sp.s / 2) / 2

    If gOpt.ThreadMode = 2 Then
        ' Overhang on the bearing side too, then thread end to end and trim
        StartSketch model, front
        DrawHex model, sp.s * MM
        sm.CreateCircleByRadius 0, 0, 0, rMin * MM
        ExtrudeLast model, ext * MM, True
        AddThreadFeature model, sp, False, MinorDia(sp), _
            FindCircularEdge(model, rMin, False), FindCircularEdge(model, rMin, True), 0
        rb = sp.s / Sqr(3) + 1
        TrimEnd model, dirN * sp.m, dirN, ext, rb, "Trim Top"
        TrimEnd model, 0, -dirN, ext, rb, "Trim Bearing Side"
    End If

    ' --- Flange / collar (rings kept clear of the thread) ---
    If f = "nutflange" Then
        StartSketch model, front
        sm.CreateCircleByRadius 0, 0, 0, sp.dc / 2 * MM
        sm.CreateCircleByRadius 0, 0, 0, rCb * MM
        ExtrudeLast model, sp.c * MM, False
    ElseIf f = "nyloc" Then
        ' Collar ring above the hex; its inside is the counterbore for the insert
        StartSketch model, front
        sm.CreateCircleByRadius 0, 0, 0, rOut * MM
        sm.CreateCircleByRadius 0, 0, 0, rCb * MM
        ExtrudeLast model, sp.hN * MM, False
    End If

    ' --- Outer chamfers: hex top face first ---
    If gOpt.NutChamfer Then
        FaceChamfer model, dirN * sp.m, dirN, gOpt.TopDiaFactor * sp.s / 2, sp.s / Sqr(3), gOpt.ChamferAngle, "Nut Chamfer 1"
        If f <> "nutflange" And Not wf Then
            FaceChamfer model, 0, -dirN, gOpt.TopDiaFactor * sp.s / 2, sp.s / Sqr(3), gOpt.ChamferAngle, "Nut Chamfer 2"
        End If
    End If
    If wf Then WasherFaceCut model, sp, -dirN

    ' --- Countersinks (clip the thread ends) and cosmetic thread ---
    csDepth = CountersinkDepth(sp)
    nCs = IIf(f = "nyloc", 1, 2)
    If gOpt.NutCountersink Then NutCountersinks model, sp, dirN, nCs
    If gOpt.ThreadMode = 1 Then
        AddCosmeticThread model, sp, FindCircularEdge(model, rMin, False), sp.d, _
            sp.m - IIf(gOpt.NutCountersink, nCs * csDepth, 0), False
    End If

    If f = "nyloc" Then
        ' Rounded inner and outer edges on the collar (nylon end)
        wall = rOut - rCb
        rf = 0.3 * (sp.hN - sp.m)
        If rf > 0.4 * wall Then rf = 0.4 * wall
        RoundEdge model, dirN * sp.hN, dirN, rOut, rf, True, "Collar Outer Round"
        RoundEdge model, dirN * sp.hN, dirN, rCb, rf, False, "Collar Inner Round"
        ' Nylon insert as its own body, so it can carry its own material and colour
        rIn = 0.95 * rMin
        Set gInsertFeat = RevolveProfile(model, Array(dirN * sp.m, dirN * sp.m, dirN * sp.hN, dirN * sp.hN), _
                              Array(rIn, rCb, rCb, rIn), False, "Nylon Insert", , , , False)
        StyleInsert model
    End If
End Sub

' Removes everything beyond a face: the slab from zFace outwards (o) by
' depth + a margin, across the whole part (radius 0 to rb)
Private Sub TrimEnd(model As Object, ByVal zFace As Double, ByVal o As Double, _
                    ByVal depth As Double, ByVal rb As Double, ByVal featName As String)
    Dim e As Double
    e = 0.1
    RevolveProfile model, Array(zFace, zFace, zFace + o * (depth + e), zFace + o * (depth + e)), _
                          Array(0, rb, rb, 0), True, featName
End Sub

' Rounds a circular edge where a face at zFace (o = out through it) meets a
' cylinder of radius rEdge. isOuter = True: material inside the cylinder
' (an outside edge); False: material outside it (a bore edge).
Private Sub RoundEdge(model As Object, ByVal zFace As Double, ByVal o As Double, ByVal rEdge As Double, _
                      ByVal rf As Double, ByVal isOuter As Boolean, ByVal featName As String)
    Dim e As Double, sg As Double, zc As Double, rc As Double, k As Double
    e = 0.1
    If isOuter Then sg = 1 Else sg = -1           ' which way is "outside the material"
    zc = zFace - o * rf                           ' arc centre
    rc = rEdge - sg * rf
    k = 0.70710678
    ' A on the face -> B beyond the face, past the edge -> C back down the side
    ' -> D on the side -> arc -> E = A's start on the face
    RevolveProfile model, Array(zFace + o * e, zFace + o * e, zc, zc, zFace), _
                          Array(rc, rEdge + sg * e * 0.5, rEdge + sg * e * 0.5, rEdge, rc), _
                          True, featName, 3, zc + o * rf * k, rc + sg * rf * k
End Sub

' Washer face on the bearing side: cuts the hex corners back to a disc of
' dw for a small height
Private Sub WasherFaceCut(model As Object, sp As FSpec, ByVal o As Double)
    Dim wfH As Double, e As Double, rb As Double
    wfH = IIf(sp.d <= 6, 0.4, IIf(sp.d <= 16, 0.6, 0.8))
    e = 0.1: rb = sp.s / Sqr(3) + 0.5
    RevolveProfile model, Array(o * e, o * e, -o * wfH, -o * wfH), _
                          Array(sp.dw / 2, rb, rb, sp.dw / 2), True, "Washer Face"
End Sub

' 120 deg countersinks: far end of the bore first (when there are two)
Private Sub NutCountersinks(model As Object, sp As FSpec, ByVal dirN As Double, ByVal n As Integer)
    If n = 2 Then BoreCountersink model, sp, dirN * sp.m, dirN, "Countersink 2"
    BoreCountersink model, sp, 0, -dirN, "Countersink 1"
End Sub

Private Function CountersinkDepth(sp As FSpec) As Double
    CountersinkDepth = (1.05 * sp.d - MinorDia(sp)) / 2 / Tan(60 * PI / 180)
End Function

' Cone opening out of a face at zFace (o = out through it) to radius rTop,
' halfAngle from the axis (60 = 120 deg included). rIn is a radius inside the
' hole (air) where the profile can close.
Private Sub ConeSink(model As Object, ByVal zFace As Double, ByVal o As Double, ByVal rTop As Double, _
                     ByVal rIn As Double, ByVal halfAngle As Double, ByVal featName As String)
    Dim e As Double, slope As Double
    e = 0.1
    slope = 1 / Tan(halfAngle * PI / 180)          ' axial per radial
    RevolveProfile model, Array(zFace + o * e, zFace + o * e, zFace - o * (rTop - rIn) * slope), _
                          Array(rTop + e / slope, rIn, rIn), True, featName
End Sub

' Cone opening out to 1.05 d at the face (ISO: d to 1.08 d), 120 deg included
Private Sub BoreCountersink(model As Object, sp As FSpec, ByVal zFace As Double, _
                            ByVal o As Double, ByVal featName As String)
    Dim rCs As Double, rIn As Double, e As Double, slope As Double
    rCs = 1.05 * sp.d / 2
    rIn = 0.8 * MinorDia(sp) / 2
    e = 0.1
    slope = CountersinkDepth(sp) / (rCs - MinorDia(sp) / 2)
    RevolveProfile model, Array(zFace + o * e, zFace + o * e, zFace - o * (rCs - rIn) * slope), _
                          Array(rCs + e / slope, rIn, rIn), True, featName
End Sub

' Nylon insert: Nylon material on its body, then a blue appearance on the
' feature and on each of its faces (face/feature appearances sit above the
' part and body ones, so the part material can't hide them)
Private Sub StyleInsert(model As Object)
    Dim faces As Variant, i As Long, body As Object, cfg As String, blue As Variant
    If gInsertFeat Is Nothing Then Exit Sub
    On Error Resume Next
    ' R, G, B, ambient, diffuse, specular, shininess, transparency, emission
    blue = Array(0.1, 0.35, 0.9, 1, 1, 0.4, 0.3, 0, 0)
    cfg = model.ConfigurationManager.ActiveConfiguration.Name
    faces = gInsertFeat.GetFaces
    If Not IsEmpty(faces) Then
        Set body = faces(0).GetBody
        If Not body Is Nothing Then body.SetMaterialProperty cfg, MATERIAL_DB, NYLON_NAME
    End If
    gInsertFeat.SetMaterialPropertyValues2 blue, 2, Nothing        ' all configurations
    If Not IsEmpty(faces) Then
        For i = LBound(faces) To UBound(faces)
            faces(i).MaterialPropertyValues = blue
        Next i
    End If
    model.GraphicsRedraw2
End Sub

Private Sub BuildWasher(model As Object, ByVal t As Integer, sp As FSpec)
    Dim front As Object, sm As Object, dirW As Double, w As Double
    Set front = GetBasePlane(model, 1)
    Set sm = model.SketchManager
    StartSketch model, front
    sm.CreateCircleByRadius 0, 0, 0, sp.wd2 / 2 * MM
    sm.CreateCircleByRadius 0, 0, 0, sp.wd1 / 2 * MM
    ExtrudeLast model, sp.wh * MM, False
    If t = FT_WASHER_CH Then
        ' ISO 7090: 30 deg chamfer on the outer edge of one face, half the thickness deep
        dirW = DirOfFarCircle(model, sp.wd2 / 2)
        EnsureSide model, dirW * sp.wh / 2, (sp.wd1 + sp.wd2) / 4
        w = (sp.wh / 2) / Tan(30 * PI / 180)
        FaceChamfer model, dirW * sp.wh, dirW, sp.wd2 / 2 - w, sp.wd2 / 2, 30, "Chamfer"
    End If
End Sub

Private Sub BuildPin(model As Object, sp As FSpec, ByVal L As Double)
    Dim front As Object
    Set front = GetBasePlane(model, 1)
    StartSketch model, front
    model.SketchManager.CreateCircleByRadius 0, 0, 0, sp.d / 2 * MM
    ExtrudeLast model, L * MM, True
    gTipDir = DirOfFarCircle(model, sp.d / 2)
    EnsureSide model, gTipDir * L / 2, sp.d / 4
    ChamferEnd model, gTipDir * L, gTipDir, sp.d / 2, sp.cPin, "End Chamfer 1"
    ChamferEnd model, 0, -gTipDir, sp.d / 2, sp.cPin, "End Chamfer 2"
End Sub

'-------------------------------------------------------------------------------
' Revolved features
'-------------------------------------------------------------------------------
' 45 deg chamfer on the end of a cylinder of radius R (mm) whose end face is
' at zFace; o points out through that face; c = radial depth
Private Sub ChamferEnd(model As Object, ByVal zFace As Double, ByVal o As Double, _
                       ByVal R As Double, ByVal c As Double, ByVal featName As String)
    Dim e As Double, mg As Double
    e = 0.1 * R
    If e > 0.5 * (R - c) Then e = 0.5 * (R - c)
    mg = 1 + 0.5 * R
    RevolveProfile model, Array(zFace + o * e, zFace + o * e, zFace - o * (c + mg)), _
                          Array(R - c - e, R + mg, R + mg), True, featName
End Sub

' Chamfer around a face at zFace (o out through it): leaves a flat face of
' radius r0 and removes everything outside a cone at angleDeg from the face,
' out to rMax (hex corner radius or outside radius)
Private Sub FaceChamfer(model As Object, ByVal zFace As Double, ByVal o As Double, ByVal r0 As Double, _
                        ByVal rMax As Double, ByVal angleDeg As Double, ByVal featName As String)
    Dim e As Double, m As Double, tn As Double
    e = 0.1: m = 0.5
    tn = Tan(angleDeg * PI / 180)
    RevolveProfile model, Array(zFace + o * e, zFace + o * e, zFace - o * (rMax + m - r0) * tn), _
                          Array(r0 - e / tn, rMax + m, rMax + m), True, featName
End Sub

' Works out which way the Right Plane sketch faces, with a tiny cut at a
' point known to be solid (whose mirror image is empty), then removes it.
Private Sub EnsureSide(model As Object, ByVal zIn As Double, ByVal rIn As Double)
    Dim f As Object, dl As Double
    If gSide <> 0 Then Exit Sub
    dl = 0.2
    If rIn - dl <= 0 Then dl = rIn / 2
    Set f = RevolveProfile(model, Array(zIn - dl, zIn + dl, zIn), Array(rIn - dl, rIn - dl, rIn + dl), True, "Side Probe")
    DeleteFeature model, f
    ' The cut's sketch can survive the delete - remove it as well
    On Error Resume Next
    Set f = Nothing
    Set f = model.FeatureByName("Side Probe Sketch")
    If Not f Is Nothing Then DeleteFeature model, f
    On Error GoTo 0
End Sub

' Revolves a closed profile about the shank axis (model Z). Points are
' (model Z, radius) in mm. Sketched on the Right Plane, where sketch Y =
' radius and sketch X = gSide * model Z. Segment arcSeg (point i to i+1) can
' be a 3-point arc through (arcMidZ, arcMidR). Cuts try the other side if
' the first misses the part; bosses need the side to be known.
Private Function RevolveProfile(model As Object, z As Variant, r As Variant, ByVal isCut As Boolean, _
                                ByVal featName As String, Optional ByVal arcSeg As Integer = -1, _
                                Optional ByVal arcMidZ As Double = 0, Optional ByVal arcMidR As Double = 0, _
                                Optional ByVal mergeBody As Boolean = True) As Object
    Dim sides As Variant, side As Variant, n As Integer, i As Integer, j As Integer
    Dim segs() As Object, sm As Object, skFeat As Object, feat As Object, zFar As Double

    n = UBound(z) - LBound(z) + 1
    If gSide <> 0 Then
        If isCut Then sides = Array(gSide, -gSide) Else sides = Array(gSide)
    Else
        If Not isCut Then Err.Raise vbObjectError + 542, , featName & ": sketch side unknown"
        sides = Array(-1, 1)
    End If
    zFar = 0
    For i = 0 To n - 1
        If Abs(z(i)) > Abs(zFar) Then zFar = z(i)
    Next i
    If Abs(zFar) < 0.001 Then zFar = 1
    ReDim segs(n - 1)

    For Each side In sides
        gStep = LCase(featName) & " profile"
        StartSketch model, GetBasePlane(model, 3)    ' Right Plane, snapping off
        Set sm = model.SketchManager
        sm.CreateCenterLine 0, 0, 0, side * zFar * MM, 0, 0
        For i = 0 To n - 1
            j = (i + 1) Mod n
            If i = arcSeg Then
                Set segs(i) = sm.Create3PointArc(side * z(i) * MM, r(i) * MM, 0, side * z(j) * MM, r(j) * MM, 0, _
                                                 side * arcMidZ * MM, arcMidR * MM, 0)
            Else
                Set segs(i) = sm.CreateLine(side * z(i) * MM, r(i) * MM, 0, side * z(j) * MM, r(j) * MM, 0)
            End If
            If segs(i) Is Nothing Then Err.Raise vbObjectError + 540, , "Could not draw the " & featName & " profile"
        Next i
        MergeCoincident model, segs

        gStep = LCase(featName) & IIf(isCut, " revolve cut", " revolve")
        model.SketchManager.AddToDB = False
        model.SketchManager.InsertSketch True
        Set skFeat = model.FeatureByPositionReverse(0)
        model.ClearSelection2 True
        skFeat.Select2 False, 0
        ' FeatureRevolve2(SingleDir, IsSolid, IsThin, IsCut, ReverseDir, BothDirUpToSame,
        '   Dir1Type=Blind, Dir2Type, Dir1Angle=360, Dir2Angle, OffRev1, OffRev2, OffDist1,
        '   OffDist2, ThinType, Thin1, Thin2, Merge, UseFeatScope, UseAutoSelect)
        Set feat = model.FeatureManager.FeatureRevolve2(True, True, False, isCut, False, False, _
            0, 0, 2 * PI, 0, False, False, 0, 0, 0, 0, 0, mergeBody, True, True)
        If Not feat Is Nothing Then
            On Error Resume Next
            feat.Name = featName
            skFeat.Name = featName & " Sketch"
            On Error GoTo 0
            gSide = side
            model.ClearSelection2 True
            Set RevolveProfile = feat
            Exit Function
        End If
        DeleteFeature model, skFeat                  ' wrong side - try the other
    Next side

    Err.Raise vbObjectError + 541, , featName & " (revolve) failed"
End Function

' Joins segment ends that sit on the same point, so the profile is closed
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

'-------------------------------------------------------------------------------
' Threads
'-------------------------------------------------------------------------------
' Modelled Thread feature (Insert > Features > Thread), cut into the cylinder.
'   external  = True for screws (Metric Die), False for nuts (Metric Tap)
'   cylDia    = actual diameter of the modelled cylinder (mm)
'   startEdge = planar circular edge where the thread starts
'   upToRef   = edge or face where it ends
'   stopShort = mm to stop before upToRef (0 = all the way)
'   overrun   = mm to carry on past upToRef (through holes: full depth to the face)
Private Sub AddThreadFeature(model As Object, sp As FSpec, ByVal external As Boolean, ByVal cylDia As Double, _
                             startEdge As Object, upToRef As Object, ByVal stopShort As Double, _
                             Optional ByVal overrun As Double = 0)
    Dim fm As Object, td As Object, feat As Object
    Set fm = model.FeatureManager

    gStep = "thread feature setup"
    If upToRef Is Nothing Then Err.Raise vbObjectError + 529, , "Thread end reference not found"
    Set td = fm.CreateDefinition(swFmSweepThread)
    If td Is Nothing Then Err.Raise vbObjectError + 530, , "Thread feature not available (needs SOLIDWORKS 2016+)"
    td.InitializeThreadData

    td.ThreadMethod = 0                                   ' 0 = cut thread, 1 = extrude
    Set td.Edge = startEdge
    td.EndCondition = swThreadEndCondition_UpToSelection
    td.SetEndConditionReference upToRef

    On Error Resume Next
    td.Type = IIf(external, "Metric Die", "Metric Tap")
    td.Size = sp.Size & "x" & Format(sp.P, "0.0#")
    td.RightHanded = Not gOpt.LeftHand
    On Error GoTo 0

    td.DiameterOverride = True
    td.Diameter = cylDia * MM
    td.PitchOverride = True
    td.Pitch = sp.P * MM

    If stopShort > 0.001 Then
        td.EndConditionOffset = True
        td.EndConditionOffsetDistance = stopShort * MM
        td.EndConditionOffsetReverse = True       ' back from the reference toward the start
    ElseIf overrun > 0.001 Then
        td.EndConditionOffset = True
        td.EndConditionOffsetDistance = overrun * MM
        td.EndConditionOffsetReverse = False      ' carry on past the reference
    End If

    gStep = "thread feature create"
    Set feat = fm.CreateFeature(td)
    If feat Is Nothing Then Err.Raise vbObjectError + 531, , _
        "Thread feature failed. Check Tools > Options > File Locations > Thread Profiles points to a folder of .sldlfp profiles."
    model.ClearSelection2 True
End Sub

' Cosmetic thread on a circular edge, blind depth (mm)
Private Sub AddCosmeticThread(model As Object, sp As FSpec, edge As Object, _
                              ByVal dia As Double, ByVal depth As Double, ByVal external As Boolean)
    Dim feat As Object
    gStep = "cosmetic thread"
    model.ClearSelection2 True
    edge.Select4 False, Nothing
    ' InsertCosmeticThread3(Standard=-1 None, Type, Size, Diameter, EndType=0 Blind, Depth, Note)
    Set feat = model.FeatureManager.InsertCosmeticThread3(-1, "", "", dia * MM, 0, depth * MM, _
        ThreadCallout(sp) & IIf(external, " - 6g", " - 6H"))
    If feat Is Nothing Then Err.Raise vbObjectError + 522, , "Cosmetic thread failed"
    model.ClearSelection2 True
End Sub

Private Function ThreadCallout(sp As FSpec) As String
    ThreadCallout = sp.Size & IIf(sp.P <> sp.PStd, "x" & Fmt(sp.P), "") & IIf(gOpt.LeftHand, " LH", "")
End Function

'-------------------------------------------------------------------------------
' Geometry helpers
'-------------------------------------------------------------------------------
' +1/-1: which way along model Z the far circle of radius r (mm) lies
Private Function DirOfFarCircle(model As Object, ByVal r As Double) As Double
    Dim p As Variant
    p = FindCircularEdge(model, r, True).GetCurve.CircleParams
    DirOfFarCircle = IIf(p(2) < 0, -1, 1)
End Function

' Deletes a feature together with anything it absorbed
Private Sub DeleteFeature(model As Object, feat As Object)
    If feat Is Nothing Then Exit Sub
    model.ClearSelection2 True
    feat.Select2 False, 0
    If Not model.Extension.DeleteSelection2(1) Then model.EditDelete   ' swDelete_Absorbed
    model.ClearSelection2 True
End Sub

' Returns the planar face of the two faces meeting at an edge
Private Function PlanarFaceOn(edge As Object) As Object
    Dim faces As Variant, i As Long
    faces = edge.GetTwoAdjacentFaces2
    If IsEmpty(faces) Then Exit Function
    For i = LBound(faces) To UBound(faces)
        If Not faces(i) Is Nothing Then
            If faces(i).GetSurface.IsPlane Then
                Set PlanarFaceOn = faces(i)
                Exit Function
            End If
        End If
    Next i
End Function

' Finds a circular edge of radius r (mm) by searching the bodies' edges.
'   pickFar = True  -> the matching circle furthest from the Front Plane
'   pickFar = False -> the matching circle nearest the Front Plane
Private Function FindCircularEdge(model As Object, ByVal r As Double, ByVal pickFar As Boolean) As Object
    Dim bodies As Variant, edges As Variant, i As Long, b As Long
    Dim crv As Object, p As Variant, best As Object
    Dim dist As Double, bestDist As Double

    bodies = model.GetBodies2(0, False)          ' swSolidBody
    If IsEmpty(bodies) Then Err.Raise vbObjectError + 521, , "No solid body found"
    If pickFar Then bestDist = -1 Else bestDist = 1E+30
    For b = LBound(bodies) To UBound(bodies)
        edges = bodies(b).GetEdges
        For i = LBound(edges) To UBound(edges)
            Set crv = edges(i).GetCurve
            If crv.IsCircle Then
                p = crv.CircleParams                 ' cx, cy, cz, ax, ay, az, radius
                If Abs(p(6) - r * MM) < 0.000001 Then
                    dist = Sqr(p(0) ^ 2 + p(1) ^ 2 + p(2) ^ 2)
                    If (pickFar And dist > bestDist) Or (Not pickFar And dist < bestDist) Then
                        bestDist = dist
                        Set best = edges(i)
                    End If
                End If
            End If
        Next i
    Next b
    If best Is Nothing Then Err.Raise vbObjectError + 521, , "No circular edge of radius " & Fmt(r) & " mm found"
    Set FindCircularEdge = best
End Function

' Part template, in order: chosen in the window this run, the one saved last
' time, the SOLIDWORKS default, otherwise asks. Whatever works is saved.
Private Function GetPartTemplate() As String
    Dim tpl As String
    If TemplateOK(gTemplate) Then GetPartTemplate = gTemplate: Exit Function
    tpl = GetSetting("FastenerGenerator", "Paths", "Template", "")
    If Not TemplateOK(tpl) Then tpl = swApp.GetUserPreferenceStringValue(8)   ' swDefaultTemplatePart
    Do While Not TemplateOK(tpl)
        tpl = InputBox("Couldn't find a usable part template at:" & vbCrLf & _
            IIf(tpl = "", "(none set)", tpl) & vbCrLf & vbCrLf & _
            "Paste the full path to a part template (.prtdot), e.g." & vbCrLf & _
            "C:\ProgramData\SOLIDWORKS\SOLIDWORKS 2024\templates\Part.prtdot", _
            "Fastener Generator - Part Template", tpl)
        If tpl = "" Then Exit Function
        tpl = Replace(tpl, """", "")
    Loop
    gTemplate = tpl
    SaveSetting "FastenerGenerator", "Paths", "Template", tpl
    GetPartTemplate = tpl
End Function

' Folder exists (an empty path doesn't count - Dir("") would return a file)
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

' File exists - read-only and hidden files included (Dir() misses those,
' and PDM vault files are read-only until checked out)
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

' A document with this path is open in SOLIDWORKS
Private Function IsOpenDoc(ByVal path As String) As Boolean
    Dim doc As Object
    On Error Resume Next
    Set doc = swApp.GetOpenDocumentByName(path)
    IsOpenDoc = Not (doc Is Nothing)
End Function

Private Function GetBasePlane(model As Object, ByVal idx As Integer) As Object
    ' Template-language independent: 1 = Front, 2 = Top, 3 = Right
    Dim f As Object, n As Integer
    Set f = model.FirstFeature
    Do While Not f Is Nothing
        If f.GetTypeName2 = "RefPlane" Then
            n = n + 1
            If n = idx Then
                Set GetBasePlane = f
                Exit Function
            End If
        End If
        Set f = f.GetNextFeature
    Loop
End Function

Private Sub StartSketch(model As Object, plane As Object)
    gStep = "start sketch"
    If plane Is Nothing Then Err.Raise vbObjectError + 512, , "Base plane not found in template"
    model.ClearSelection2 True
    plane.Select2 False, 0
    model.SketchManager.InsertSketch True
    model.SketchManager.AddToDB = True       ' no snapping / inference
End Sub

Private Sub ExtrudeLast(model As Object, ByVal depth As Double, ByVal reverseDir As Boolean)
    Dim sk As Object, feat As Object
    gStep = "extrude " & Format(depth * 1000, "0.0#") & " mm"
    model.SketchManager.AddToDB = False
    model.SketchManager.InsertSketch True
    Set sk = model.FeatureByPositionReverse(0)
    model.ClearSelection2 True
    sk.Select2 False, 0
    Set feat = model.FeatureManager.FeatureExtrusion2(True, False, reverseDir, _
        0, 0, depth, 0, False, False, False, False, 0, 0, _
        False, False, False, False, True, True, True, 0, 0, False)
    If feat Is Nothing Then Err.Raise vbObjectError + 513, , "Extrusion failed"
End Sub

' Hexagon centred on origin, vertices on a circle of radius s/sqrt(3).
Private Sub DrawHex(model As Object, ByVal acrossFlats As Double)
    Dim rc As Double, segs As Variant, flag As Boolean, attempt As Integer
    gStep = "draw hexagon"
    rc = acrossFlats / Sqr(3)
    flag = True
    For attempt = 1 To 2
        segs = model.SketchManager.CreatePolygon(0, 0, 0, rc, 0, 0, 6, flag)
        If HexSideOK(segs, rc) Then Exit Sub
        DeleteSegs model, segs
        flag = Not flag
    Next attempt
    Err.Raise vbObjectError + 514, , "Could not create hexagon"
End Sub

Private Function HexSideOK(segs As Variant, ByVal rc As Double) As Boolean
    Dim i As Long
    If IsEmpty(segs) Then Exit Function
    For i = LBound(segs) To UBound(segs)
        If segs(i).GetType = 0 Then
            HexSideOK = (Abs(segs(i).GetLength - rc) < 0.000001)
            Exit Function
        End If
    Next i
End Function

Private Sub DeleteSegs(model As Object, segs As Variant)
    Dim i As Long
    If IsEmpty(segs) Then Exit Sub
    model.ClearSelection2 True
    For i = LBound(segs) To UBound(segs)
        segs(i).Select4 True, Nothing
    Next i
    model.EditDelete
End Sub

'-------------------------------------------------------------------------------
' Mate reference
'-------------------------------------------------------------------------------
' One mate reference called "Fastener" on every part, so fasteners snap into
' holes and onto each other when dropped into an assembly:
'   primary   = the seating face (coincident): under the head, the nut or
'               washer bearing face, the top of a countersunk head or the
'               socket end of a set screw
'   secondary = the thread / shank / bore cylinder (concentric)
' Dowel pins get the concentric reference only. Reference type "Default"
' lets SOLIDWORKS choose coincident for a flat face and concentric for a
' cylinder. Seating faces are anti-aligned (face to face); flush faces
' (countersunk top, set screw socket end) and cylinders use "Any". The
' values are the swconst enum names, so they always match your SOLIDWORKS
' version. A missing reference never stops the part being built.
Private Sub AddMateReference(model As Object, ByVal t As Integer, sp As FSpec, ByVal L As Double)
    Dim cyl As Object, pln As Object, r As Double, zp As Double, align As Long, usePlane As Boolean
    Dim feat As Object

    gStep = "mate reference"
    On Error Resume Next
    usePlane = True
    Select Case Fam(t)
        Case "hex", "flange", "shcs", "button"
            r = sp.d / 2: zp = 0: align = swMateReferenceAlignment_AntiAligned   ' underside of the head
        Case "csk"
            r = sp.d / 2: zp = -gTipDir * sp.kSh: align = swMateReferenceAlignment_Any   ' flush top of the head
        Case "set"
            r = sp.d / 2: zp = gTipDir * L: align = swMateReferenceAlignment_Any         ' flush socket end
        Case "nut", "nutflange", "nyloc"
            r = MinorDia(sp) / 2: zp = 0: align = swMateReferenceAlignment_AntiAligned   ' bearing face
        Case "washer"
            r = sp.wd1 / 2: zp = 0: align = swMateReferenceAlignment_AntiAligned         ' plain (unchamfered) face
        Case Else
            r = sp.d / 2: usePlane = False
    End Select

    Set cyl = FindCylFace(model, r)
    If usePlane Then Set pln = FindPlaneFaceAt(model, zp)
    If cyl Is Nothing Then Exit Sub

    model.ClearSelection2 True
    If pln Is Nothing Then
        Set feat = model.FeatureManager.InsertMateReference2("Fastener", cyl, swMateReferenceType_default, _
                       swMateReferenceAlignment_Any, False, Nothing, swMateReferenceType_default, _
                       swMateReferenceAlignment_Any, False, Nothing, swMateReferenceType_default, _
                       swMateReferenceAlignment_Any)
    Else
        Set feat = model.FeatureManager.InsertMateReference2("Fastener", pln, swMateReferenceType_default, _
                       align, False, cyl, swMateReferenceType_default, swMateReferenceAlignment_Any, False, _
                       Nothing, swMateReferenceType_default, swMateReferenceAlignment_Any)
    End If
    model.ClearSelection2 True
End Sub

' Largest cylindrical face of radius r (mm) on the main body
Private Function FindCylFace(model As Object, ByVal r As Double) As Object
    Dim bodies As Variant, faces As Variant, b As Long, i As Long, srf As Object, p As Variant
    Dim a As Double, best As Double
    bodies = model.GetBodies2(0, False)
    If IsEmpty(bodies) Then Exit Function
    For b = LBound(bodies) To UBound(bodies)
        faces = bodies(b).GetFaces
        For i = LBound(faces) To UBound(faces)
            Set srf = faces(i).GetSurface
            If srf.IsCylinder Then
                p = srf.CylinderParams                ' origin xyz, axis xyz, radius
                If Abs(p(6) - r * MM) < 0.000001 Then
                    a = faces(i).GetArea
                    If a > best Then best = a: Set FindCylFace = faces(i)
                End If
            End If
        Next i
    Next b
End Function

' Largest flat face square to the axis at model Z = z (mm)
Private Function FindPlaneFaceAt(model As Object, ByVal z As Double) As Object
    Dim bodies As Variant, faces As Variant, b As Long, i As Long, srf As Object, p As Variant
    Dim a As Double, best As Double
    bodies = model.GetBodies2(0, False)
    If IsEmpty(bodies) Then Exit Function
    For b = LBound(bodies) To UBound(bodies)
        faces = bodies(b).GetFaces
        For i = LBound(faces) To UBound(faces)
            Set srf = faces(i).GetSurface
            If srf.IsPlane Then
                p = srf.PlaneParams                   ' normal xyz, point xyz
                If Abs(Abs(p(2)) - 1) < 0.000001 And Abs(p(5) - z * MM) < 0.0000001 Then
                    a = faces(i).GetArea
                    If a > best Then best = a: Set FindPlaneFaceAt = faces(i)
                End If
            End If
        Next i
    Next b
End Function

'===============================================================================
' Properties & naming
'===============================================================================
Private Sub ApplyProperties(model As Object, ByVal t As Integer, sp As FSpec, ByVal L As Double)
    Dim cpm As Object, matName As String, matDb As String
    Set cpm = model.Extension.CustomPropertyManager("")
    cpm.Add3 "Description", 30, Description(t, sp, L), 2
    cpm.Add3 "Standard", 30, IIf(gOpt.Custom, "Custom (based on " & StandardName(t, sp) & ")", StandardName(t, sp)), 2
    cpm.Add3 "Size", 30, sp.Size, 2
    cpm.Add3 "Grade", 30, EffGrade(t), 2
    If HasThread(t) Then
        cpm.Add3 "Pitch", 30, Fmt(sp.P), 2
        cpm.Add3 "Thread", 30, ThreadCallout(sp), 2
        cpm.Add3 "ThreadType", 30, Choose(gOpt.ThreadMode + 1, "None", "Cosmetic", "Modelled"), 2
    End If
    If NeedsLength(t) Then
        cpm.Add3 "Length", 30, FmtLen(L), 2
        If IsHeadedScrew(t) And gOpt.ThreadMode > 0 Then cpm.Add3 "ThreadLength", 30, Fmt(ThreadLength(t, sp, L)), 2
    End If
    If IsPin(t) Then cpm.Add3 "Tolerance", 30, "m6", 2
    cpm.Add3 "PartNo", 30, FileStem(t, sp, L), 2

    On Error Resume Next
    model.SetMaterialPropertyName2 "", MATERIAL_DB, gOpt.Material
    ' (read into a variable first: with Resume Next, an error inside an If
    ' condition would run the block)
    matName = "?"
    matName = model.GetMaterialPropertyName2("", matDb)
    If matName <> "?" And LCase(matName) <> LCase(gOpt.Material) Then
        gMatWarn = "Material " & Chr(34) & gOpt.Material & Chr(34) & " wasn't found in the SOLIDWORKS " & _
                   "Materials library, so no material was applied. Check the exact name (Edit Material)."
    End If
    If t = FT_NUT_NYLOC Then StyleInsert model      ' re-apply after the part material
    On Error GoTo 0
End Sub

' Links the Material property to the part's material, then saves again.
' Save3's error / warning arguments are outputs, so they must be Long
' variables - literal 0s give "Type mismatch" (error 13).
Private Sub SetMaterialLink(model As Object)
    Dim fname As String, errs As Long, warns As Long
    gStep = "material property (the part is already saved)"
    fname = Mid(model.GetPathName, InStrRev(model.GetPathName, "\") + 1)
    If fname = "" Then Exit Sub
    model.Extension.CustomPropertyManager("").Add3 "Material", 30, """SW-Material@" & fname & """", 2
    model.Save3 1, errs, warns
End Sub

' Standard for the type, switching to the fine-pitch standard when one exists
Private Function StandardName(ByVal t As Integer, sp As FSpec) As String
    If HasThread(t) And sp.P <> sp.PStd And FineStd(t) <> "-" Then
        StandardName = FineStd(t)
    Else
        StandardName = CoarseStd(t)
    End If
End Function

Private Function Description(ByVal t As Integer, sp As FSpec, ByVal L As Double) As String
    If IsPin(t) Then
        Description = DescName(t) & " " & sp.Size & " x " & FmtLen(L)
    ElseIf Fam(t) = "washer" Then
        Description = DescName(t) & " " & sp.Size
    ElseIf NeedsLength(t) Then
        Description = DescName(t) & " " & ThreadCallout(sp) & " x " & FmtLen(L)
    Else
        Description = DescName(t) & " " & ThreadCallout(sp)
    End If
    Description = Description & " - " & EffGrade(t)
    If gOpt.Custom Then Description = Description & " (CUSTOM)"
End Function

Private Function FileStem(ByVal t As Integer, sp As FSpec, ByVal L As Double) As String
    FileStem = Replace(StandardName(t, sp), " ", "") & "_" & sp.Size
    If HasThread(t) Then FileStem = FileStem & "x" & Fmt(sp.P)      ' pitch always shown
    If NeedsLength(t) Then FileStem = FileStem & "x" & FmtLen(L)
    FileStem = FileStem & "_" & Replace(EffGrade(t), " ", "")          ' 8.8, 200HV, A2-70
    If HasThread(t) And gOpt.LeftHand Then FileStem = FileStem & "_LH"
    If gOpt.Custom Then FileStem = FileStem & "_CUSTOM"
End Function

Private Sub SetDefaultOptions()
    gOpt.ThreadMode = 2
    gOpt.LeftHand = False
    gOpt.TipChamfer = True
    gOpt.TipChamferSize = 0
    gOpt.HeadChamfer = True
    gOpt.NutChamfer = True
    gOpt.NutCountersink = True
    gOpt.WasherFace = False
    gOpt.TopDiaFactor = 0.95
    gOpt.ChamferAngle = 30
    gOpt.ThreadLen = 0
    gOpt.Material = MATERIAL_NAME
    gOpt.Grade = ""
    gOpt.Custom = False
End Sub

' Numbers for text: always a "." decimal point, whatever the Windows locale
Private Function Fmt(ByVal x As Double) As String
    Fmt = Replace(Format(x, "0.0##"), ",", ".")
End Function

' Lengths without a trailing ".0" (25, 12.5)
Private Function FmtLen(ByVal x As Double) As String
    FmtLen = Replace(Format(x, "0.##"), ",", ".")
    If Right(FmtLen, 1) = "." Then FmtLen = Left(FmtLen, Len(FmtLen) - 1)
End Function

'===============================================================================
' Prompt menus (used when the FastenerForm UserForm isn't installed)
' Enter = default, B = back one step, Cancel = quit.
'===============================================================================
Private Sub RunPrompts()
    Dim cat As Integer, t As Integer, level As Integer, mode As Integer
    Dim sp As FSpec, L As Double, folder As String, ans As String
    Dim stp As Integer, dirn As Integer, r As Integer, v As Double, n As Integer, types As Variant, i As Integer
    Dim newSp As FSpec, menu As String, msg As String, sizes As Variant, b As Boolean

    cat = 1: t = FT_HEX_SCREW: level = 1: mode = 1
    folder = GetSetting("FastenerGenerator", "Paths", "OutputFolder", _
             GetSetting("FastenerGenerator", "Paths", "BatchFolder", "C:\Fasteners"))
    stp = 1: dirn = 1

    Do
        r = NAV_OK
        Select Case stp
            Case 1 ' group
                r = AskChoice("Fastener group:" & vbCrLf & vbCrLf & _
                    "1 = Hex head screws and bolts" & vbCrLf & "2 = Socket head screws" & vbCrLf & _
                    "3 = Set screws" & vbCrLf & "4 = Nuts" & vbCrLf & "5 = Washers" & vbCrLf & _
                    "6 = Dowel pins", cat, 1, 6, cat)
                If r = NAV_BACK Then r = NAV_STAY

            Case 2 ' type within the group
                types = Choose(cat, Array(1, 2, 3, 4, 5), Array(6, 7, 8, 9), Array(10, 11, 12, 13), _
                               Array(14, 15, 16, 17, 18, 19), Array(20, 21, 22, 23, 24), Array(25, 26))
                menu = "Type:" & vbCrLf
                n = 1
                For i = 0 To UBound(types)
                    menu = menu & vbCrLf & (i + 1) & " = " & FG_TypeLabel(CInt(types(i)))
                    If types(i) = t Then n = i + 1
                Next i
                r = AskChoice(menu, n, 1, UBound(types) + 1, n)
                If r = NAV_OK Then
                    If types(n - 1) <> t Then sp.Size = ""      ' new type: reload the size
                    t = types(n - 1)
                End If

            Case 3 ' basic / advanced
                r = AskChoice("Options:" & vbCrLf & vbCrLf & "1 = Basic (ISO defaults)" & vbCrLf & _
                    "2 = Advanced (thread type, chamfers, material, dimensions...)", level, 1, 2, level)
                If r = NAV_OK And level = 1 Then SetDefaultOptions

            Case 4
                If level = 2 Then r = AskGlobalOptions(t) Else r = PassThrough(dirn)

            Case 5 ' grade (skipped when the type has only one)
                If UBound(GradeList(t)) > 0 Then r = AskGrade(t) Else r = PassThrough(dirn)

            Case 6 ' single / batch
                r = AskChoice("Mode:" & vbCrLf & vbCrLf & "1 = Single part" & vbCrLf & _
                    "2 = Batch - all sizes" & IIf(NeedsLength(t), " and standard lengths", "") & _
                    ", saved to a folder", mode, 1, 2, mode)

            Case 7 ' size or folder
                If mode = 1 Then
                    sizes = SizeList(t)
                    r = Ask("Size (" & Join(sizes, ", ") & "):", IIf(sp.Size = "", sizes(0), sp.Size), ans)
                    If r = NAV_OK Then
                        ans = NormaliseSize(t, ans)
                        If ans <> sp.Size Then
                            If GetSpec(t, ans, newSp) Then
                                sp = newSp: L = 0
                                gOpt.ThreadLen = 0: gOpt.TipChamferSize = 0
                            Else
                                MsgBox "Size '" & ans & "' isn't available for this type.", vbExclamation, APP_TITLE
                                r = NAV_STAY
                            End If
                        End If
                    End If
                Else
                    r = Ask("Output folder for the batch (must exist):", folder, ans)
                    If r = NAV_OK Then
                        ans = Trim(Replace(ans, Chr(34), ""))
                        If Right(ans, 1) <> "\" Then ans = ans & "\"
                        If Not FolderOK(ans) Then
                            MsgBox "Folder not found: " & ans, vbExclamation, APP_TITLE
                            r = NAV_STAY
                        Else
                            folder = ans
                            SaveSetting "FastenerGenerator", "Paths", "OutputFolder", folder
                        End If
                    End If
                End If

            Case 8 ' pitch (single) or fine pitches too (batch)
                If mode = 1 And HasThread(t) Then
                    r = AskNum("Thread pitch for " & sp.Size & " (mm):" & vbCrLf & vbCrLf & _
                        "Coarse = " & Fmt(sp.PStd) & IIf(FineStd(t) <> "-" And FinePitches(sp.Size) <> "", _
                        vbCrLf & "Fine (" & FineStd(t) & ") = " & FinePitches(sp.Size), ""), sp.P, v)
                    If r = NAV_OK Then
                        If v >= sp.d / 2 Then
                            MsgBox "Pitch " & Fmt(v) & " is too coarse for " & sp.Size & ".", vbExclamation, APP_TITLE
                            r = NAV_STAY
                        Else
                            sp.P = v
                            If Not PitchIsStandard(t, sp) Then
                                If MsgBox(sp.Size & "x" & Fmt(sp.P) & " isn't a standard pitch for this type." & vbCrLf & _
                                    "Build it anyway, marked CUSTOM?", vbYesNo + vbQuestion, APP_TITLE) = vbNo Then r = NAV_STAY
                            End If
                        End If
                    End If
                ElseIf mode = 2 And FineStd(t) <> "-" Then
                    r = AskYesNo("Also build the standard fine pitches (" & FineStd(t) & ")?", gBatchFine, b)
                    If r = NAV_OK Then gBatchFine = b
                Else
                    r = PassThrough(dirn)
                End If

            Case 9 ' length (single) or overwrite (batch)
                If mode = 1 And NeedsLength(t) Then
                    r = AskNum("Length (mm)" & IIf(t = FT_CSK, ", overall including the head", ", under the head") & ":", _
                               IIf(L > 0, L, DefaultLength(t, sp)), v)
                    If r = NAV_OK Then L = v
                ElseIf mode = 2 Then
                    r = AskYesNo("Replace files that already exist in the folder?" & vbCrLf & _
                                 "(N = skip them and only add the missing ones)", gOverwrite, b)
                    If r = NAV_OK Then gOverwrite = b
                Else
                    r = PassThrough(dirn)
                End If

            Case 10 ' bolt long enough?
                If dirn = 1 And mode = 1 And BoltTooShort(t, sp, L) Then
                    Select Case MsgBox(sp.Size & " x " & FmtLen(L) & " is too short for a partially threaded " & _
                            StandardName(t, sp) & " bolt (b = " & BoltThreadB(sp, L) & " mm)." & vbCrLf & vbCrLf & _
                            "Yes = build it as a fully threaded " & StandardName(ScrewForBolt(t), sp) & " screw" & vbCrLf & _
                            "No = go back and change the length" & vbCrLf & "Cancel = quit", _
                            vbYesNoCancel + vbQuestion, APP_TITLE)
                        Case vbYes: t = ScrewForBolt(t)
                        Case vbNo: r = NAV_BACK
                        Case Else: r = NAV_QUIT
                    End Select
                Else
                    r = PassThrough(dirn)
                End If

            Case 11 ' dimensions
                If mode = 1 And level = 2 Then r = AskDimensions(t, sp, L) Else r = PassThrough(dirn)

            Case Else
                Exit Do
        End Select

        Select Case r
            Case NAV_QUIT: Exit Sub
            Case NAV_BACK: stp = stp - 1: dirn = -1
            Case NAV_OK: stp = stp + 1: dirn = 1
        End Select
        If stp < 1 Then stp = 1: dirn = 1
    Loop

    If mode = 2 Then
        RunBatch t, folder
    Else
        msg = ValidateSpec(t, sp, L)
        If msg <> "" Then MsgBox msg & vbCrLf & "Nothing was built.", vbExclamation, APP_TITLE: Exit Sub
        gOpt.Custom = IsCustom(t, sp, L)
        BuildSingle t, sp, L
    End If
End Sub

' Grade menu. The material follows the grade (steel / A2 / A4) unless it was
' changed to something else.
Private Function AskGrade(ByVal t As Integer) As Integer
    Dim g As Variant, menu As String, i As Integer, n As Integer, cur As String
    g = GradeList(t)
    cur = EffGrade(t)
    menu = "Grade / property class:" & vbCrLf
    n = 1
    For i = 0 To UBound(g)
        menu = menu & vbCrLf & (i + 1) & " = " & g(i) & IIf(g(i) = DefaultGrade(t), "   (usual)", "")
        If g(i) = cur Then n = i + 1
    Next i
    AskGrade = AskChoice(menu, n, 1, UBound(g) + 1, n)
    If AskGrade = NAV_OK Then
        If LCase(gOpt.Material) = LCase(GradeMaterial(cur)) Then gOpt.Material = GradeMaterial(CStr(g(n - 1)))
        gOpt.Grade = g(n - 1)
    End If
End Function

Private Function PassThrough(ByVal dirn As Integer) As Integer
    PassThrough = IIf(dirn = 1, NAV_OK, NAV_BACK)
End Function

Private Function AskGlobalOptions(ByVal t As Integer) As Integer
    Dim keys As Variant, q As Integer, dirn As Integer, r As Integer, n As Integer, b As Boolean
    Dim ans As String, fl As String
    keys = Array("thread", "lh", "tip", "head", "nutch", "nutcs", "wf", "mat")
    fl = OptFlags(t)
    q = 0: dirn = 1
    Do While q >= 0 And q <= UBound(keys)
        r = NAV_OK
        Select Case keys(q)
            Case "thread"
                If InStr(fl, " THR ") > 0 Then
                    r = AskChoice("Thread:" & vbCrLf & vbCrLf & "0 = None" & vbCrLf & _
                        "1 = Cosmetic thread (light, fast in big assemblies)" & vbCrLf & _
                        "2 = Modelled Thread feature (real geometry)", gOpt.ThreadMode, 0, 2, n)
                    If r = NAV_OK Then gOpt.ThreadMode = n
                Else
                    r = PassThrough(dirn)
                End If
            Case "lh"
                If InStr(fl, " THR ") > 0 And gOpt.ThreadMode > 0 Then
                    r = AskYesNo("Left-hand thread?", gOpt.LeftHand, b)
                    If r = NAV_OK Then gOpt.LeftHand = b
                Else
                    r = PassThrough(dirn)
                End If
            Case "tip"
                If InStr(fl, " TIP ") > 0 Then
                    r = AskYesNo("Chamfer the screw tip?", gOpt.TipChamfer, b)
                    If r = NAV_OK Then gOpt.TipChamfer = b
                Else
                    r = PassThrough(dirn)
                End If
            Case "head"
                If InStr(fl, " HEAD ") > 0 Then
                    r = AskYesNo("Head finish (hex head chamfer, or cap screw socket chamfer and rounded head)?", gOpt.HeadChamfer, b)
                    If r = NAV_OK Then gOpt.HeadChamfer = b
                Else
                    r = PassThrough(dirn)
                End If
            Case "nutch"
                If InStr(fl, " NCH ") > 0 Then
                    r = AskYesNo("Chamfer the hex faces of the nut?", gOpt.NutChamfer, b)
                    If r = NAV_OK Then gOpt.NutChamfer = b
                Else
                    r = PassThrough(dirn)
                End If
            Case "nutcs"
                If InStr(fl, " NCS ") > 0 Then
                    r = AskYesNo("Countersink the threaded bore (120 deg)?", gOpt.NutCountersink, b)
                    If r = NAV_OK Then gOpt.NutCountersink = b
                Else
                    r = PassThrough(dirn)
                End If
            Case "wf"
                If InStr(fl, " WF ") > 0 Then
                    r = AskYesNo("Washer face on the bearing side?", gOpt.WasherFace, b)
                    If r = NAV_OK Then gOpt.WasherFace = b
                Else
                    r = PassThrough(dirn)
                End If
            Case "mat"
                r = Ask("Material (exact name from the SOLIDWORKS Materials library), e.g." & vbCrLf & _
                    "Plain Carbon Steel, Alloy Steel, AISI 304, AISI 316 Stainless Steel Sheet (SS), Brass", _
                    gOpt.Material, ans)
                If r = NAV_OK Then gOpt.Material = ans
        End Select
        Select Case r
            Case NAV_QUIT: AskGlobalOptions = NAV_QUIT: Exit Function
            Case NAV_BACK: q = q - 1: dirn = -1
            Case NAV_OK: q = q + 1: dirn = 1
        End Select
    Loop
    AskGlobalOptions = IIf(q < 0, NAV_BACK, NAV_OK)
End Function

Private Function AskDimensions(ByVal t As Integer, sp As FSpec, ByVal L As Double) As Integer
    Dim keys As Variant, q As Integer, dirn As Integer, r As Integer, v As Double, msg As String
    Dim key As String, applies As Boolean
    keys = DimKeys(t)
    q = 0: dirn = 1
    Do
        Do While q >= 0 And q <= UBound(keys)
            key = keys(q)
            Select Case key
                Case "thr": applies = gOpt.ThreadMode > 0
                Case "tip": applies = gOpt.TipChamfer
                Case "hexf", "hexa": applies = (IsHexHead(t) And gOpt.HeadChamfer) Or (IsNut(t) And gOpt.NutChamfer)
                Case "dw": applies = gOpt.WasherFace
                Case Else: applies = True
            End Select
            If applies Then
                r = AskNum(DimLabel(t, key), GetDimVal(t, sp, L, key), v)
                If r = NAV_OK Then SetDimVal t, sp, L, key, v
            Else
                r = PassThrough(dirn)
            End If
            Select Case r
                Case NAV_QUIT: AskDimensions = NAV_QUIT: Exit Function
                Case NAV_BACK: q = q - 1: dirn = -1
                Case NAV_OK: q = q + 1: dirn = 1
            End Select
        Loop
        If q < 0 Then AskDimensions = NAV_BACK: Exit Function
        msg = ValidateSpec(t, sp, L)
        If msg = "" Then Exit Do
        MsgBox msg & vbCrLf & "Check the values again.", vbExclamation, APP_TITLE
        q = 0: dirn = 1
    Loop
    AskDimensions = NAV_OK
End Function

Private Function Ask(ByVal prompt As String, ByVal dflt As String, ByRef ans As String) As Integer
    Dim t As String
    t = InputBox(prompt & vbCrLf & vbCrLf & "Enter = default    B = back    Cancel = quit", APP_TITLE, dflt)
    If StrPtr(t) = 0 Then Ask = NAV_QUIT: Exit Function
    t = Trim(t)
    If LCase(t) = "b" Or LCase(t) = "back" Or t = "<" Then Ask = NAV_BACK: Exit Function
    If t = "" Then t = dflt
    ans = t
    Ask = NAV_OK
End Function

Private Function AskNum(ByVal prompt As String, ByVal dflt As Double, ByRef v As Double) As Integer
    Dim t As String, r As Integer
    Do
        r = Ask(prompt, Fmt(dflt), t)
        If r <> NAV_OK Then AskNum = r: Exit Function
        v = Val(Replace(t, ",", "."))
        If v > 0 Then Exit Do
        MsgBox "Please enter a positive number.", vbExclamation, APP_TITLE
    Loop
    AskNum = NAV_OK
End Function

Private Function AskChoice(ByVal prompt As String, ByVal dflt As Integer, ByVal lo As Integer, _
                           ByVal hi As Integer, ByRef v As Integer) As Integer
    Dim t As String, r As Integer
    Do
        r = Ask(prompt, CStr(dflt), t)
        If r <> NAV_OK Then AskChoice = r: Exit Function
        If IsNumeric(t) Then
            If Val(t) >= lo And Val(t) <= hi And Val(t) = Int(Val(t)) Then v = Val(t): Exit Do
        End If
        MsgBox "Please enter a number from " & lo & " to " & hi & ".", vbExclamation, APP_TITLE
    Loop
    AskChoice = NAV_OK
End Function

Private Function AskYesNo(ByVal prompt As String, ByVal dflt As Boolean, ByRef v As Boolean) As Integer
    Dim t As String, r As Integer
    Do
        r = Ask(prompt & "   (Y / N)", IIf(dflt, "Y", "N"), t)
        If r <> NAV_OK Then AskYesNo = r: Exit Function
        Select Case UCase(Left(t, 1))
            Case "Y": v = True: Exit Do
            Case "N": v = False: Exit Do
        End Select
        MsgBox "Please enter Y or N (or B to go back).", vbExclamation, APP_TITLE
    Loop
    AskYesNo = NAV_OK
End Function
