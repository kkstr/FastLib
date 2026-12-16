Attribute VB_Name = "BearingGenerator"
'===============================================================================
' BearingGenerator - SolidWorks VBA macro
'
' Builds rolling bearings as SolidWorks parts, boundary dimensions per ISO:
'
'   Type                                        Series        Standard
'   1  Deep groove ball bearing                 60, 62, 63    ISO 15
'        open, 2Z (shields) or 2RS (seals)
'   2  Angular contact ball bearing, 40 deg     72 B, 73 B    ISO 15
'   3  Cylindrical roller bearing, NU           NU 2, NU 3    ISO 15
'   4  Thrust ball bearing, single direction    511, 512      ISO 104
'
' Bore codes 00-20 (10 to 100 mm). Boundary dimensions (d, D, B or T) and
' the minimum corner radius r come from the standard tables. The internal design
' (ball / roller size and count, raceway shape) is NOT standardised - it is
' the maker's - so these are representative values, editable in the window.
' Check against your supplier's catalogue before relying on them.
'
' Each part is one file with separate bodies (rings or washers, balls or
' rollers, shields or seals), or a "simplified envelope": one solid ring of
' d x D x B with rounded corners, for big assemblies.
'
' Two mate references: "Shaft" (bore + inner ring / shaft washer face) and
' "Housing" (outside diameter + outer ring / housing washer face).
'
' Single parts are only saved if you say Yes. Batch builds every size of a
' series into a folder (skipping or replacing files that already exist;
' read-only / checked-in files are never touched).
'
' User interface: the BearingForm UserForm (paste BearingForm_code.txt into
' a UserForm named BearingForm).
'
' Needs SOLIDWORKS 2016 or later and the "SOLIDWORKS <year> Constant type
' library" reference (Tools > References, ticked by default in new macros).
'===============================================================================
Option Explicit

Private Const MM As Double = 0.001          ' API works in metres
Private Const PI As Double = 3.14159265358979
Private Const MATERIAL_DB As String = "SOLIDWORKS Materials"
Private Const MATERIAL_NAME As String = "Alloy Steel"
Private Const APP_TITLE As String = "Bearing Generator"
Private Const REG_APP As String = "BearingGenerator"

' Bearing types
Private Const BT_DEEP As Integer = 1
Private Const BT_ANGULAR As Integer = 2
Private Const BT_NU As Integer = 3
Private Const BT_THRUST As Integer = 4
Private Const BT_LAST As Integer = 4

' Seal variants (deep groove only)
Private Const SEAL_OPEN As Integer = 0
Private Const SEAL_2Z As Integer = 1
Private Const SEAL_2RS As Integer = 2

'-------------------------------------------------------------------------------
' Boundary dimension tables (mm), one value per bore code 00..20:
' bore d = 10, 12, 15, 17, then 5 x code (20 ... 100). "-" = not made.
'-------------------------------------------------------------------------------
' Dimension series 10 (60xx)
Private Const S60_D As String = "26 28 32 35 42 47 55 62 68 75 80 90 95 100 110 115 125 130 140 145 150"
Private Const S60_B As String = "8 8 9 10 12 12 13 14 15 16 16 18 18 18 20 20 22 22 24 24 24"
Private Const S60_R As String = "0.3 0.3 0.3 0.3 0.6 0.6 1 1 1 1 1 1.1 1.1 1.1 1.1 1.1 1.1 1.1 1.5 1.5 1.5"
' Dimension series 02 (62xx, 72xx B, NU 2xx)
Private Const S62_D As String = "30 32 35 40 47 52 62 72 80 85 90 100 110 120 125 130 140 150 160 170 180"
Private Const S62_B As String = "9 10 11 12 14 15 16 17 18 19 20 21 22 23 24 25 26 28 30 32 34"
Private Const S62_R As String = "0.6 0.6 0.6 0.6 1 1 1 1.1 1.1 1.1 1.1 1.5 1.5 1.5 1.5 1.5 2 2 2 2.1 2.1"
' Dimension series 03 (63xx, 73xx B, NU 3xx)
Private Const S63_D As String = "35 37 42 47 52 62 72 80 90 100 110 120 130 140 150 160 170 180 190 200 215"
Private Const S63_B As String = "11 12 13 14 15 17 19 21 23 25 27 29 31 33 35 37 39 41 43 45 47"
Private Const S63_R As String = "0.6 1 1 1 1.1 1.1 1.1 1.5 1.5 1.5 2 2 2.1 2.1 2.1 2.1 2.1 3 3 3 3"
' Thrust, dimension series 11 (511xx) - T = height
Private Const S511_D As String = "24 26 28 30 35 42 47 52 60 65 70 78 85 90 95 100 105 110 120 - 135"
Private Const S511_T As String = "9 9 9 9 10 11 11 12 13 14 14 16 17 18 18 19 19 19 22 - 25"
Private Const S511_R As String = "0.3 0.3 0.3 0.3 0.6 0.6 0.6 0.6 0.6 0.6 0.6 1 1 1 1 1 1 1 1 - 1"
' Thrust, dimension series 12 (512xx)
Private Const S512_D As String = "26 28 32 35 40 47 52 62 68 73 78 90 95 100 105 110 115 125 135 - 150"
Private Const S512_T As String = "11 11 12 12 14 15 16 18 19 20 22 25 26 27 27 27 28 31 35 - 38"
Private Const S512_R As String = "0.6 0.6 0.6 0.6 0.6 0.6 0.6 1 1 1 1 1 1 1 1 1 1 1 1.1 - 1.1"

' One bearing. Fields that don't apply stay 0.
Private Type BSpec
    Desig As String     ' 6204, 7204 B, NU 204, 51204
    Series As String    ' 60 62 63 / 72 73 / 2 3 (NU) / 511 512
    Code As Integer     ' bore code 0..20
    dBore As Double     ' d
    dOut As Double      ' D
    wid As Double       ' B (radial) or T (thrust height)
    r As Double         ' corner radius (minimum per ISO 582), modelled as a fillet
    dw As Double        ' ball / roller diameter (representative)
    nz As Integer       ' number of balls / rollers (representative)
    lw As Double        ' roller length (NU)
End Type

' Build options
Private Type BOpts
    Seal As Integer          ' SEAL_OPEN / SEAL_2Z / SEAL_2RS (deep groove)
    Envelope As Boolean      ' simplified envelope instead of full detail
    Material As String
    Custom As Boolean        ' boundary dimensions differ from the standard
End Type

Private swApp As Object
Private gOpt As BOpts
Private gStep As String
Private gFirstErr As String
Private gTemplate As String
Private gMatWarn As String
Private gChoice As Variant
Private gSubmitted As Boolean
Private gOverwrite As Boolean

'===============================================================================
' Entry point
'===============================================================================
Sub main()
    Dim frm As Object, errText As String
    Set swApp = Application.SldWorks
    gTemplate = "": gSubmitted = False: gOverwrite = False
    SetDefaultOptions

    On Error Resume Next
    Set frm = VBA.UserForms.Add("BearingForm")
    If Err.Number <> 0 Then errText = Err.Description
    On Error GoTo 0
    If frm Is Nothing Then
        MsgBox "The Bearing Generator window couldn't open." & vbCrLf & errText & vbCrLf & vbCrLf & _
               "Insert a UserForm named BearingForm in this macro and paste the code from " & _
               "BearingForm_code.txt into it.", vbExclamation, APP_TITLE
        Exit Sub
    End If
    frm.Show
    On Error Resume Next
    Unload frm
    On Error GoTo 0
    If gSubmitted Then RunChoice gChoice
End Sub

Private Sub SetDefaultOptions()
    gOpt.Seal = SEAL_OPEN
    gOpt.Envelope = False
    gOpt.Material = MATERIAL_NAME
    gOpt.Custom = False
End Sub

'===============================================================================
' Type and series registry
'===============================================================================
Private Function BTypeName(ByVal t As Integer) As String
    BTypeName = Choose(t, "Deep groove ball bearing", "Angular contact ball bearing, 40 deg", _
                          "Cylindrical roller bearing, NU", "Thrust ball bearing, single direction")
End Function

Private Function DescName(ByVal t As Integer) As String
    DescName = Choose(t, "DEEP GROOVE BALL BEARING", "ANGULAR CONTACT BALL BEARING", _
                         "CYLINDRICAL ROLLER BEARING", "THRUST BALL BEARING")
End Function

Private Function StdName(ByVal t As Integer) As String
    If t = BT_THRUST Then StdName = "ISO 104" Else StdName = "ISO 15"
End Function

Private Function TolName(ByVal t As Integer) As String
    If t = BT_THRUST Then TolName = "Normal (ISO 199)" Else TolName = "Normal (ISO 492)"
End Function

' Series keys per type
Private Function SeriesKeys(ByVal t As Integer) As Variant
    Select Case t
        Case BT_DEEP: SeriesKeys = Array("60", "62", "63")
        Case BT_ANGULAR: SeriesKeys = Array("72", "73")
        Case BT_NU: SeriesKeys = Array("2", "3")
        Case Else: SeriesKeys = Array("511", "512")
    End Select
End Function

Private Function SeriesLabel(ByVal t As Integer, ByVal key As String) As String
    Select Case t
        Case BT_DEEP: SeriesLabel = key & "xx  (dimension series " & DimSeries(key) & ")"
        Case BT_ANGULAR: SeriesLabel = key & "xx B  (dimension series " & DimSeries(key) & ")"
        Case BT_NU: SeriesLabel = "NU " & key & "xx  (dimension series " & DimSeries(key) & ")"
        Case Else: SeriesLabel = key & "xx  (dimension series " & DimSeries(key) & ")"
    End Select
End Function

Private Function DimSeries(ByVal key As String) As String
    Select Case key
        Case "60": DimSeries = "10"
        Case "62", "72", "2": DimSeries = "02"
        Case "63", "73", "3": DimSeries = "03"
        Case "511": DimSeries = "11"
        Case Else: DimSeries = "12"
    End Select
End Function

' Table behind a series: outside dia, width / height, corner radius
Private Function SerTable(ByVal key As String, ByVal what As String) As String
    Dim base As String
    Select Case key
        Case "60": base = "60"
        Case "62", "72", "2": base = "62"
        Case "63", "73", "3": base = "63"
        Case Else: base = key
    End Select
    Select Case base & what
        Case "60D": SerTable = S60_D
        Case "60B": SerTable = S60_B
        Case "60R": SerTable = S60_R
        Case "62D": SerTable = S62_D
        Case "62B": SerTable = S62_B
        Case "62R": SerTable = S62_R
        Case "63D": SerTable = S63_D
        Case "63B": SerTable = S63_B
        Case "63R": SerTable = S63_R
        Case "511D": SerTable = S511_D
        Case "511B": SerTable = S511_T
        Case "511R": SerTable = S511_R
        Case "512D": SerTable = S512_D
        Case "512B": SerTable = S512_T
        Case "512R": SerTable = S512_R
    End Select
End Function

' Smallest bore code made in a series (NU bearings start at 15 / 17 mm)
Private Function MinCode(ByVal t As Integer, ByVal key As String) As Integer
    If t = BT_NU Then MinCode = IIf(key = "2", 2, 3) Else MinCode = 0
End Function

Private Function BoreOf(ByVal code As Integer) As Double
    Select Case code
        Case 0: BoreOf = 10
        Case 1: BoreOf = 12
        Case 2: BoreOf = 15
        Case 3: BoreOf = 17
        Case Else: BoreOf = 5 * code
    End Select
End Function

Private Function Designation(ByVal t As Integer, ByVal key As String, ByVal code As Integer) As String
    Select Case t
        Case BT_ANGULAR: Designation = key & Format(code, "00") & " B"
        Case BT_NU: Designation = "NU " & key & Format(code, "00")
        Case Else: Designation = key & Format(code, "00")
    End Select
End Function

Private Function Tv(ByVal tbl As String, ByVal i As Integer) As Double
    Dim v As String
    v = Split(tbl, " ")(i)
    If v = "-" Then Tv = -1 Else Tv = Val(v)
End Function

' Standard boundary dimensions + representative internal design.
' False if that size isn't made.
Private Function GetSpec(ByVal t As Integer, ByVal key As String, ByVal code As Integer, sp As BSpec) As Boolean
    Dim blank As BSpec
    sp = blank
    If code < MinCode(t, key) Or code > 20 Then Exit Function
    If SerTable(key, "D") = "" Then Exit Function
    sp.Series = key: sp.Code = code
    sp.Desig = Designation(t, key, code)
    sp.dBore = BoreOf(code)
    sp.dOut = Tv(SerTable(key, "D"), code)
    sp.wid = Tv(SerTable(key, "B"), code)
    sp.r = Tv(SerTable(key, "R"), code)
    If sp.dOut < 0 Or sp.wid < 0 Or sp.r < 0 Then Exit Function
    InternalDesign t, sp
    GetSpec = True
End Function

' Representative ball / roller size and count (not standardised)
Private Sub InternalDesign(ByVal t As Integer, sp As BSpec)
    Dim dm As Double
    dm = (sp.dBore + sp.dOut) / 2
    Select Case t
        Case BT_DEEP, BT_ANGULAR
            sp.dw = Round(0.295 * (sp.dOut - sp.dBore) * 20, 0) / 20      ' 6204: 7.95 (real 7.94)
            If sp.dw > 0.62 * sp.wid Then sp.dw = Round(0.62 * sp.wid * 20, 0) / 20
            sp.nz = Int(IIf(t = BT_DEEP, 0.62, 0.78) * PI * dm / sp.dw)      ' 6204: 8 balls
        Case BT_NU
            sp.dw = Round(0.27 * (sp.dOut - sp.dBore) * 20, 0) / 20
            sp.lw = Round(0.6 * sp.wid * 20, 0) / 20
            sp.nz = Int(0.8 * PI * dm / sp.dw)
        Case BT_THRUST
            sp.dw = 0.55 * sp.wid
            If sp.dw > 0.34 * (sp.dOut - sp.dBore) Then sp.dw = 0.34 * (sp.dOut - sp.dBore)
            sp.dw = Round(sp.dw * 20, 0) / 20
            sp.nz = Int(0.85 * PI * dm / sp.dw)
    End Select
    If sp.nz < 3 Then sp.nz = 3
End Sub

'===============================================================================
' Choice array (from the form):
'   0 type, 1 series key, 2 bore code, 3 seal, 4 envelope (Boolean),
'   5 mode (1 single, 2 batch), 6 folder, 7 offer to save (Boolean),
'   8 batch: replace existing (Boolean), 9 material, 10 template,
'   11 dimension keys (array), 12 dimension values (array)
'===============================================================================
Private Sub RunChoice(ch As Variant)
    Dim t As Integer, sp As BSpec
    If Not ApplyChoice(ch, t, sp) Then Exit Sub
    If ch(5) = 2 Then
        RunBatch t, CStr(ch(1)), CStr(ch(6))
    Else
        gOpt.Custom = IsCustom(t, sp)
        BuildSingle t, sp, IIf(ch(7), CStr(ch(6)), "")
    End If
End Sub

Private Function ApplyChoice(ch As Variant, t As Integer, sp As BSpec) As Boolean
    Dim keys As Variant, vals As Variant, i As Integer, tpl As String
    t = ch(0)
    If t < 1 Or t > BT_LAST Then Exit Function
    If Not GetSpec(t, CStr(ch(1)), CInt(ch(2)), sp) Then Exit Function
    gOpt.Seal = IIf(t = BT_DEEP, CInt(ch(3)), SEAL_OPEN)
    gOpt.Envelope = CBool(ch(4))
    gOverwrite = CBool(ch(8))
    If Trim(CStr(ch(9))) <> "" Then gOpt.Material = Trim(CStr(ch(9))) Else gOpt.Material = MATERIAL_NAME
    tpl = Trim(Replace(CStr(ch(10)), Chr(34), ""))
    If TemplateOK(tpl) Then gTemplate = tpl
    keys = ch(11): vals = ch(12)
    If IsArray(keys) Then
        For i = LBound(keys) To UBound(keys)
            SetDimVal sp, CStr(keys(i)), CDbl(vals(i))
        Next i
    End If
    ApplyChoice = True
End Function

' Boundary dimensions changed = CUSTOM (internal design isn't standardised)
Private Function IsCustom(ByVal t As Integer, sp As BSpec) As Boolean
    Dim std As BSpec
    GetSpec t, sp.Series, sp.Code, std
    IsCustom = Differs(sp.dBore, std.dBore) Or Differs(sp.dOut, std.dOut) Or _
               Differs(sp.wid, std.wid) Or Differs(sp.r, std.r)
End Function

Private Function Differs(ByVal a As Double, ByVal b As Double) As Boolean
    Differs = Abs(a - b) > 0.0005
End Function

' Editable values: boundary dimensions, then the internal design
Private Function DimKeys(ByVal t As Integer, ByVal envelope As Boolean) As Variant
    Dim k As String
    k = "d D B r"
    If Not envelope Then
        If t = BT_NU Then k = k & " dw lw z" Else k = k & " dw z"
    End If
    DimKeys = Split(k, " ")
End Function

Private Function DimLabel(ByVal t As Integer, ByVal key As String) As String
    Select Case key
        Case "d": DimLabel = IIf(t = BT_THRUST, "Shaft washer bore d (mm)", "Bore d (mm)")
        Case "D": DimLabel = IIf(t = BT_THRUST, "Housing washer OD D (mm)", "Outside diameter D (mm)")
        Case "B": DimLabel = IIf(t = BT_THRUST, "Height T (mm)", "Width B (mm)")
        Case "r": DimLabel = "Corner radius r (mm)"
        Case "dw": DimLabel = IIf(t = BT_NU, "Roller diameter (mm)", "Ball diameter (mm)")
        Case "lw": DimLabel = "Roller length (mm)"
        Case "z": DimLabel = IIf(t = BT_NU, "Number of rollers", "Number of balls")
    End Select
End Function

' VBA names are not case sensitive, so the keys "d" and "D" are told apart here
Private Function GetDimVal(sp As BSpec, ByVal key As String) As Double
    If key = "d" Then GetDimVal = sp.dBore: Exit Function
    If key = "D" Then GetDimVal = sp.dOut: Exit Function
    Select Case key
        Case "B": GetDimVal = sp.wid
        Case "r": GetDimVal = sp.r
        Case "dw": GetDimVal = sp.dw
        Case "lw": GetDimVal = sp.lw
        Case "z": GetDimVal = sp.nz
    End Select
End Function

Private Sub SetDimVal(sp As BSpec, ByVal key As String, ByVal v As Double)
    If v < 0 Then Exit Sub
    If key = "d" Then sp.dBore = v: Exit Sub
    If key = "D" Then sp.dOut = v: Exit Sub
    Select Case key
        Case "B": sp.wid = v
        Case "r": sp.r = v
        Case "dw": sp.dw = v
        Case "lw": sp.lw = v
        Case "z": sp.nz = CInt(v)
    End Select
End Sub

'===============================================================================
' Checks before modelling. Returns the first problem, or "".
'===============================================================================
Private Function ValidateSpec(ByVal t As Integer, sp As BSpec) As String
    Dim m As String, dm As Double, h As Double, Rg As Double, rsi As Double, rso As Double
    Dim y As Double, tRec As Double, g As Double, tw As Double, gap As Double, xg As Double
    Chk m, sp.dBore <= 0, "Enter a bore."
    Chk m, sp.dOut <= sp.dBore + 2, "Outside diameter must be well over the bore."
    Chk m, sp.wid <= 0, "Enter a width / height."
    Chk m, sp.r >= (sp.dOut - sp.dBore) / 8 Or sp.r >= sp.wid / 4, "Corner radius is too big for the ring section."
    If m <> "" Or gOpt.Envelope Then ValidateSpec = m: Exit Function

    dm = (sp.dBore + sp.dOut) / 2: h = sp.wid / 2
    Chk m, sp.dw <= 0, "Enter a ball / roller diameter."
    Chk m, sp.nz < 3, "Use at least 3 balls / rollers."
    If m <> "" Then ValidateSpec = m: Exit Function
    Chk m, dm * Sin(PI / sp.nz) <= sp.dw + 0.2, "Too many balls / rollers - they overlap."

    Select Case t
        Case BT_DEEP, BT_ANGULAR
            Rg = 0.52 * sp.dw: rsi = dm / 2 - 0.3 * sp.dw: rso = dm / 2 + 0.3 * sp.dw
            Chk m, rsi <= sp.dBore / 2 + sp.r + 0.3, "Ball is too big - the inner ring gets too thin."
            Chk m, rso >= sp.dOut / 2 - sp.r - 0.3, "Ball is too big - the outer ring gets too thin."
            ' widest groove opening: the low shoulder (40 deg) or a normal one
            If t = BT_ANGULAR Then y = Sqr(Rg ^ 2 - (0.12 * sp.dw) ^ 2) Else y = Sqr(Rg ^ 2 - (0.3 * sp.dw) ^ 2)
            If t = BT_DEEP And gOpt.Seal <> SEAL_OPEN Then
                tRec = ShieldRecess(sp)
                Chk m, y >= h - tRec - 0.1, "Ball is too big for the width with shields / seals."
                Chk m, sp.dw / 2 + 0.1 >= h - 0.15 - ShieldThick(sp), "Ball is too big for the width with shields / seals."
            Else
                Chk m, y >= h - 0.1, "Ball is too big for the width."
            End If
        Case BT_NU
            Chk m, (sp.dOut - sp.dBore) / 2 - sp.dw <= 2 * sp.r + 1, "Roller is too big for the ring section."
            Chk m, sp.lw <= 0, "Enter a roller length."
            Chk m, sp.lw / 2 + 0.05 >= h - 0.5, "Roller is too long - no room for the outer ring ribs."
        Case BT_THRUST
            g = 0.15 * sp.dw: tw = (sp.wid - sp.dw) / 2 + g
            gap = WasherGap(sp): Rg = 0.52 * sp.dw
            xg = Sqr(Rg ^ 2 - (sp.dw / 2 - g) ^ 2)
            Chk m, sp.dw >= 0.8 * sp.wid, "Ball is too big for the height."
            Chk m, tw <= sp.r + 0.5, "Washers get too thin - reduce the ball diameter."
            Chk m, dm / 2 - xg <= sp.dBore / 2 + gap + 0.3 Or dm / 2 + xg >= sp.dOut / 2 - gap - 0.3, _
                "Ball is too big for the washer width."
    End Select
    ValidateSpec = m
End Function

Private Sub Chk(msg As String, ByVal bad As Boolean, ByVal text As String)
    If msg = "" And bad Then msg = text
End Sub

' Depth of the shield / seal recess in the outer ring
Private Function ShieldRecess(sp As BSpec) As Double
    ShieldRecess = 0.12 * sp.wid
    If ShieldRecess < 0.6 Then ShieldRecess = 0.6
End Function

' Shield (2Z) or seal (2RS) thickness
Private Function ShieldThick(sp As BSpec) As Double
    If gOpt.Seal = SEAL_2Z Then
        ShieldThick = 0.3 * ShieldRecess(sp)
        If ShieldThick < 0.3 Then ShieldThick = 0.3
    Else
        ShieldThick = ShieldRecess(sp) - 0.25
    End If
End Function

' Clearance between a thrust washer and the other washer's bore / OD
Private Function WasherGap(sp As BSpec) As Double
    WasherGap = 0.04 * (sp.dOut - sp.dBore)
    If WasherGap < 0.3 Then WasherGap = 0.3
End Function

'===============================================================================
' Public interface used by BearingForm
'===============================================================================
Public Function BG_TypeCount() As Integer
    BG_TypeCount = BT_LAST
End Function

Public Function BG_TypeLabel(ByVal t As Integer) As String
    BG_TypeLabel = BTypeName(t) & "  (" & StdName(t) & ")"
End Function

Public Function BG_SeriesKeys(ByVal t As Integer) As Variant
    BG_SeriesKeys = SeriesKeys(t)
End Function

Public Function BG_SeriesLabel(ByVal t As Integer, ByVal key As String) As String
    BG_SeriesLabel = SeriesLabel(t, key)
End Function

' Sizes made in a series: bore codes, and labels like "6204   20 x 47 x 14"
Public Function BG_SizeCodes(ByVal t As Integer, ByVal key As String) As Variant
    Dim c As Integer, sp As BSpec, out As String
    For c = 0 To 20
        If GetSpec(t, key, c, sp) Then out = out & IIf(out = "", "", " ") & c
    Next c
    BG_SizeCodes = Split(out, " ")
End Function

Public Function BG_SizeLabel(ByVal t As Integer, ByVal key As String, ByVal code As Integer) As String
    Dim sp As BSpec
    If GetSpec(t, key, code, sp) Then
        BG_SizeLabel = sp.Desig & "   " & FmtLen(sp.dBore) & " x " & FmtLen(sp.dOut) & " x " & FmtLen(sp.wid)
    End If
End Function

Public Function BG_HasSeals(ByVal t As Integer) As Boolean
    BG_HasSeals = (t = BT_DEEP)
End Function

Public Function BG_DimKeys(ByVal t As Integer, ByVal envelope As Boolean) As Variant
    BG_DimKeys = DimKeys(t, envelope)
End Function

Public Function BG_DimLabel(ByVal t As Integer, ByVal key As String) As String
    BG_DimLabel = DimLabel(t, key)
End Function

Public Function BG_DimValue(ByVal t As Integer, ByVal key As String, ByVal code As Integer, _
                            ByVal dimKey As String) As Double
    Dim sp As BSpec
    If GetSpec(t, key, code, sp) Then BG_DimValue = GetDimVal(sp, dimKey)
End Function

Public Function BG_Preview(ch As Variant) As String
    Dim t As Integer, sp As BSpec, keep As BOpts, msg As String
    keep = gOpt
    If Not ApplyChoice(ch, t, sp) Then
        BG_Preview = "Choose a size"
    ElseIf Not TemplateInChoiceOK(ch) Then
        BG_Preview = "Check: part template not found (or not a .prtdot file)"
    ElseIf ch(5) = 2 Then
        BG_Preview = "Batch: every size of " & SeriesLabel(t, CStr(ch(1))) & IIf(gOpt.Envelope, ", simplified", "") & _
                     IIf(gOverwrite, " - existing files replaced", " - existing files skipped")
    Else
        gOpt.Custom = IsCustom(t, sp)
        msg = ValidateSpec(t, sp)
        If msg <> "" Then
            BG_Preview = "Check: " & msg
        Else
            BG_Preview = IIf(gOpt.Custom, "Custom (based on " & StdName(t) & ")", StdName(t)) & _
                         "     File: " & FileStem(t, sp) & ".SLDPRT"
        End If
    End If
    gOpt = keep
End Function

' "" = OK, otherwise the problem to show
Public Function BG_Check(ch As Variant) As String
    Dim t As Integer, sp As BSpec, keep As BOpts, msg As String
    keep = gOpt
    If Not ApplyChoice(ch, t, sp) Then
        msg = "That size isn't available."
    ElseIf Not TemplateInChoiceOK(ch) Then
        msg = "The part template wasn't found, or isn't a .prtdot file:" & vbCrLf & ch(10)
    ElseIf ch(5) = 2 Then
        If Not FolderOK(CStr(ch(6))) Then msg = "Choose an existing output folder for the batch."
    Else
        msg = ValidateSpec(t, sp)
        If msg = "" And ch(7) And Not FolderOK(CStr(ch(6))) Then _
            msg = "The output folder doesn't exist (or untick 'Offer to save')."
    End If
    gOpt = keep
    BG_Check = msg
End Function

Public Sub BG_Submit(ch As Variant)
    gChoice = ch
    gSubmitted = True
End Sub

Private Function TemplateInChoiceOK(ch As Variant) As Boolean
    Dim tpl As String
    tpl = Trim(Replace(CStr(ch(10)), Chr(34), ""))
    TemplateInChoiceOK = (tpl = "") Or TemplateOK(tpl)
End Function

' Saved template, else the fastener macro's, else the SOLIDWORKS default
Public Function BG_Template() As String
    BG_Template = GetSetting(REG_APP, "Paths", "Template", "")
    If BG_Template = "" Then BG_Template = GetSetting("FastenerGenerator", "Paths", "Template", "")
    If BG_Template = "" Then BG_Template = swApp.GetUserPreferenceStringValue(8)
End Function

Public Sub BG_SaveTemplate(ByVal tpl As String)
    tpl = Trim(Replace(tpl, Chr(34), ""))
    If TemplateOK(tpl) Then SaveSetting REG_APP, "Paths", "Template", tpl
End Sub

Public Function BG_DefaultMaterial() As String
    BG_DefaultMaterial = MATERIAL_NAME
End Function

'===============================================================================
' Single part: build, then save only if you say so
'===============================================================================
Private Sub BuildSingle(ByVal t As Integer, sp As BSpec, ByVal folder As String)
    Dim model As Object, path As String, errs As Long, warns As Long
    Dim errText As String, savedAs As String, msg As String
    msg = ValidateSpec(t, sp)
    If msg <> "" Then MsgBox msg & vbCrLf & "Nothing was built.", vbExclamation, APP_TITLE: Exit Sub

    On Error GoTo fail
    gMatWarn = ""
    Set model = BuildBearing(t, sp)
    model.ShowNamedView2 "*Isometric", 7
    model.ViewZoomtofit2
    If gMatWarn <> "" Then MsgBox gMatWarn, vbExclamation, APP_TITLE

    gStep = "save"
    folder = Trim(Replace(folder, Chr(34), ""))
    If folder = "" Then Exit Sub
    If Right(folder, 1) <> "\" Then folder = folder & "\"
    If Not FolderOK(folder) Then
        MsgBox "Folder not found: " & folder & vbCrLf & "Part left open unsaved.", vbExclamation, APP_TITLE
        Exit Sub
    End If
    path = folder & FileStem(t, sp) & ".SLDPRT"
    If FileExists(path) Then
        If FileReadOnly(path) Then
            MsgBox FileStem(t, sp) & ".SLDPRT in" & vbCrLf & folder & vbCrLf & _
                   "is read-only (checked in to a PDM vault?). Part left open unsaved.", vbExclamation, APP_TITLE
            Exit Sub
        End If
        If IsOpenDoc(path) Then
            MsgBox FileStem(t, sp) & ".SLDPRT is already open in SOLIDWORKS - close it to replace it." & _
                   vbCrLf & "The new part is left open unsaved.", vbExclamation, APP_TITLE
            Exit Sub
        End If
        If MsgBox(FileStem(t, sp) & ".SLDPRT already exists in" & vbCrLf & folder & vbCrLf & "Overwrite it?" & _
                  vbCrLf & vbCrLf & "(No = leave the new part open, unsaved)", _
                  vbYesNo + vbQuestion + vbDefaultButton2, APP_TITLE) = vbNo Then Exit Sub
    Else
        If MsgBox("Save " & FileStem(t, sp) & ".SLDPRT in" & vbCrLf & folder & "?" & vbCrLf & vbCrLf & _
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
    errText = "Error " & Err.Number & ": " & Err.Description
    On Error Resume Next
    If Not model Is Nothing Then savedAs = model.GetPathName
    MsgBox "Failed at step: " & gStep & vbCrLf & vbCrLf & errText & vbCrLf & vbCrLf & _
        IIf(savedAs <> "", "The part was saved as:" & vbCrLf & savedAs, _
            "The part is left open so you can see where it stopped."), vbCritical, APP_TITLE
End Sub

'===============================================================================
' Batch: every size of the series
'===============================================================================
Private Sub RunBatch(ByVal t As Integer, ByVal key As String, ByVal folder As String)
    Dim c As Integer, sp As BSpec, nOK As Long, nRep As Long, nSkip As Long, nBad As Long
    Dim nRO As Long, nFail As Long
    folder = Trim(Replace(folder, Chr(34), ""))
    If Right(folder, 1) <> "\" Then folder = folder & "\"
    gFirstErr = "": gMatWarn = ""
    gOpt.Custom = False
    For c = 0 To 20
        If GetSpec(t, key, c, sp) Then
            Select Case BuildAndSave(t, sp, folder)
                Case 1: nOK = nOK + 1
                Case 3: nRep = nRep + 1
                Case 0: nSkip = nSkip + 1
                Case 2: nBad = nBad + 1
                Case 4: nRO = nRO + 1
                Case Else: nFail = nFail + 1
            End Select
        End If
    Next c
    MsgBox "Batch complete." & vbCrLf & _
        "Created: " & nOK & vbCrLf & _
        IIf(gOverwrite, "Replaced: " & nRep & vbCrLf & _
            "Not replaced (file is read-only - checked in to PDM?): " & nRO & vbCrLf, _
            "Skipped (already exist): " & nSkip & vbCrLf) & _
        "Skipped (internal design doesn't fit): " & nBad & vbCrLf & _
        "Failed: " & nFail & _
        IIf(gFirstErr <> "", vbCrLf & vbCrLf & "First failure:" & vbCrLf & gFirstErr, "") & _
        IIf(gMatWarn <> "", vbCrLf & vbCrLf & gMatWarn, ""), _
        IIf(nFail > 0 Or nRO > 0, vbExclamation, vbInformation), APP_TITLE
End Sub

' 1 created, 3 replaced, 0 skipped (exists), 2 not valid, 4 read-only, -1 failed
Private Function BuildAndSave(ByVal t As Integer, sp As BSpec, ByVal folder As String) As Integer
    Dim path As String, model As Object, errs As Long, warns As Long, existed As Boolean
    path = folder & FileStem(t, sp) & ".SLDPRT"
    existed = FileExists(path)
    If existed And Not gOverwrite Then BuildAndSave = 0: Exit Function
    If ValidateSpec(t, sp) <> "" Then BuildAndSave = 2: Exit Function
    If existed Then
        If FileReadOnly(path) Then BuildAndSave = 4: Exit Function
        If IsOpenDoc(path) Then
            gStep = "replace (the existing file is open in SOLIDWORKS - close it and run the batch again)"
            GoTo fail
        End If
    End If

    On Error GoTo fail
    Set model = BuildBearing(t, sp)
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
        gFirstErr = FileStem(t, sp) & vbCrLf & "Step: " & gStep
        If Err.Number <> 0 Then gFirstErr = gFirstErr & vbCrLf & "Error " & Err.Number & ": " & Err.Description
    End If
    On Error Resume Next
    If Not model Is Nothing Then swApp.CloseDoc model.GetTitle
    BuildAndSave = -1
End Function

'===============================================================================
' Geometry. The bearing axis is model Y: ring profiles are sketched on the
' Front Plane (sketch x = radius, sketch y = axial) and revolved about a
' vertical centerline; balls and rollers are placed on the Top Plane.
'===============================================================================
Private Function BuildBearing(ByVal t As Integer, sp As BSpec) As Object
    Dim model As Object, tpl As String
    gStep = "new part from template"
    tpl = GetPartTemplate()
    If tpl = "" Then Err.Raise vbObjectError + 610, , "No part template chosen"
    Set model = swApp.NewDocument(tpl, 0, 0, 0)
    If model Is Nothing Then
        gTemplate = ""
        Err.Raise vbObjectError + 611, , "SolidWorks could not create a part from template:" & vbCrLf & tpl
    End If

    If gOpt.Envelope Then
        BuildEnvelope model, sp
    Else
        Select Case t
            Case BT_DEEP, BT_ANGULAR: BuildBallRadial model, t, sp
            Case BT_NU: BuildNU model, sp
            Case BT_THRUST: BuildThrust model, sp
        End Select
    End If

    model.ClearSelection2 True
    AddMateRefs model, t, sp
    gStep = "custom properties"
    ApplyProperties model, t, sp
    model.ForceRebuild3 False
    Set BuildBearing = model
End Function

' One solid ring, d x D x B, rounded corners
Private Sub BuildEnvelope(model As Object, sp As BSpec)
    Dim ri As Double, ro As Double, h As Double, r As Double, P As Collection
    ri = sp.dBore / 2: ro = sp.dOut / 2: h = sp.wid / 2: r = sp.r
    Set P = New Collection
    Fillet P, ri, -h + r, ri + r, -h, ri, -h: Fillet P, ro - r, -h, ro, -h + r, ro, -h
    Fillet P, ro, h - r, ro - r, h, ro, h: Fillet P, ri + r, h, ri, h - r, ri, h
    RevolveRing model, P, "Bearing Envelope", True
End Sub

' Deep groove and angular contact: inner ring, outer ring, balls, and for
' deep groove 2Z / 2RS, shields or seals in a recess in the outer ring
Private Sub BuildBallRadial(model As Object, ByVal t As Integer, sp As BSpec)
    Dim dm As Double, h As Double, Rg As Double, rsi As Double, rso As Double, rsoLow As Double
    Dim yi As Double, yo As Double, yoLow As Double, ri As Double, ro As Double, r As Double
    Dim sealed As Boolean, tRec As Double, rRec As Double, P As Collection, i As Integer
    Dim ts As Double, y1 As Double, y2 As Double, rIn As Double, sd As Integer, feat As Object

    dm = (sp.dBore + sp.dOut) / 2: h = sp.wid / 2: r = sp.r
    ri = sp.dBore / 2: ro = sp.dOut / 2
    Rg = 0.52 * sp.dw                                ' raceway groove radius
    rsi = dm / 2 - 0.3 * sp.dw                       ' inner ring shoulder
    rso = dm / 2 + 0.3 * sp.dw                       ' outer ring shoulder
    rsoLow = IIf(t = BT_ANGULAR, dm / 2 + 0.12 * sp.dw, rso)   ' 40 deg: low shoulder one side
    yi = Sqr(Rg ^ 2 - (dm / 2 - rsi) ^ 2)
    yo = Sqr(Rg ^ 2 - (rso - dm / 2) ^ 2)
    yoLow = Sqr(Rg ^ 2 - (rsoLow - dm / 2) ^ 2)
    sealed = (t = BT_DEEP And gOpt.Seal <> SEAL_OPEN)
    tRec = ShieldRecess(sp)
    rRec = rso + 0.35 * (ro - r - rso)

    ' --- Inner ring ---
    Set P = New Collection
    Fillet P, ri, -h + r, ri + r, -h, ri, -h: AddPt P, rsi, -h: AddPt P, rsi, -yi
    AddArcTo P, rsi, yi, dm / 2 - Rg, 0
    AddPt P, rsi, h: Fillet P, ri + r, h, ri, h - r, ri, h
    RevolveRing model, P, "Inner Ring", True

    ' --- Outer ring ---
    Set P = New Collection
    Fillet P, ro - r, -h, ro, -h + r, ro, -h: Fillet P, ro, h - r, ro - r, h, ro, h
    If sealed Then
        AddPt P, rRec, h: AddPt P, rRec, h - tRec: AddPt P, rso, h - tRec
    Else
        AddPt P, rso, h
    End If
    AddPt P, rso, yo
    AddArcTo P, rsoLow, -yoLow, dm / 2 + Rg, 0
    If sealed Then
        AddPt P, rso, -h + tRec: AddPt P, rRec, -h + tRec: AddPt P, rRec, -h
    Else
        AddPt P, rsoLow, -h
    End If
    RevolveRing model, P, "Outer Ring", False

    ' --- Shields (steel) or seals (rubber), one each side ---
    If sealed Then
        ts = ShieldThick(sp)
        rIn = IIf(gOpt.Seal = SEAL_2Z, rsi + 0.15, rsi + 0.02)   ' seal lip almost touches
        For sd = -1 To 1 Step 2
            y2 = sd * (h - 0.15): y1 = sd * (h - 0.15 - ts)
            Set P = New Collection
            AddPt P, rIn, y1: AddPt P, rRec - 0.05, y1: AddPt P, rRec - 0.05, y2: AddPt P, rIn, y2
            Set feat = RevolveRing(model, P, IIf(gOpt.Seal = SEAL_2Z, "Shield ", "Seal ") & IIf(sd < 0, "1", "2"), False)
            If gOpt.Seal = SEAL_2Z Then Paint feat, Array(0.35, 0.37, 0.4) Else Paint feat, Array(0.08, 0.08, 0.08)
        Next sd
    End If

    ' --- Balls ---
    Balls model, dm / 2, sp.dw / 2, sp.nz
End Sub

' NU: inner ring without ribs, outer ring with two ribs, cylindrical rollers
Private Sub BuildNU(model As Object, sp As BSpec)
    Dim dm As Double, h As Double, r As Double, ri As Double, ro As Double
    Dim rir As Double, ror As Double, rRib As Double, gw As Double, P As Collection, feat As Object
    dm = (sp.dBore + sp.dOut) / 2: h = sp.wid / 2: r = sp.r
    ri = sp.dBore / 2: ro = sp.dOut / 2
    rir = dm / 2 - sp.dw / 2 - 0.02                  ' inner raceway (small gap to the rollers)
    ror = dm / 2 + sp.dw / 2 + 0.02                  ' outer raceway
    rRib = dm / 2 + 0.2 * sp.dw                      ' rib bore: holds the roller ends
    gw = sp.lw / 2 + 0.05                            ' half the space between the ribs

    Set P = New Collection
    Fillet P, ri, -h + r, ri + r, -h, ri, -h: AddPt P, rir, -h: AddPt P, rir, h
    Fillet P, ri + r, h, ri, h - r, ri, h
    RevolveRing model, P, "Inner Ring", True

    Set P = New Collection
    Fillet P, ro - r, -h, ro, -h + r, ro, -h: Fillet P, ro, h - r, ro - r, h, ro, h: AddPt P, rRib, h
    AddPt P, rRib, gw: AddPt P, ror, gw: AddPt P, ror, -gw: AddPt P, rRib, -gw
    AddPt P, rRib, -h
    RevolveRing model, P, "Outer Ring", False

    Set feat = Rollers(model, dm / 2, sp.dw / 2, sp.lw, sp.nz)
    Paint feat, Array(0.82, 0.84, 0.88)
End Sub

' Thrust: shaft washer (bottom, bore d), housing washer (top, OD D), balls
' between them in grooves
Private Sub BuildThrust(model As Object, sp As BSpec)
    Dim dm As Double, h As Double, r As Double, ri As Double, ro As Double, g As Double
    Dim tw As Double, ys As Double, Rg As Double, xg As Double, gap As Double, i As Integer
    Dim P As Collection, feat As Object, roS As Double, riH As Double
    dm = (sp.dBore + sp.dOut) / 2: h = sp.wid / 2: r = sp.r
    ri = sp.dBore / 2: ro = sp.dOut / 2
    g = 0.15 * sp.dw: Rg = 0.52 * sp.dw
    tw = (sp.wid - sp.dw) / 2 + g                    ' washer thickness
    ys = -h + tw                                     ' shaft washer raceway face
    xg = Sqr(Rg ^ 2 - (sp.dw / 2 - g) ^ 2)           ' half width of the groove at the face
    gap = WasherGap(sp)
    roS = ro - gap: riH = ri + gap

    Set P = New Collection
    Fillet P, ri, -h + r, ri + r, -h, ri, -h: Fillet P, roS - r, -h, roS, -h + r, roS, -h
    AddPt P, roS, ys: AddPt P, dm / 2 + xg, ys
    AddArcTo P, dm / 2 - xg, ys, dm / 2, -Rg
    AddPt P, ri, ys
    RevolveRing model, P, "Shaft Washer", True

    Set P = New Collection
    Fillet P, ro, h - r, ro - r, h, ro, h: Fillet P, riH + r, h, riH, h - r, riH, h
    AddPt P, riH, -ys: AddPt P, dm / 2 - xg, -ys
    AddArcTo P, dm / 2 + xg, -ys, dm / 2, Rg
    AddPt P, ro, -ys
    RevolveRing model, P, "Housing Washer", False

    Balls model, dm / 2, sp.dw / 2, sp.nz
End Sub

'-------------------------------------------------------------------------------
' Profile building. A profile is a Collection of points Array(x, y, arcMid)
' where arcMid is Empty for a straight segment to the next point, or
' Array(x, y) for an arc through that point to the next point.
'-------------------------------------------------------------------------------
Private Sub AddPt(P As Collection, ByVal x As Double, ByVal y As Double)
    Dim last As Variant
    If P.Count > 0 Then
        last = P(P.Count)
        If Abs(last(0) - x) < 0.000001 And Abs(last(1) - y) < 0.000001 Then Exit Sub   ' zero radius
    End If
    P.Add Array(x, y, Empty)
End Sub

' Rounded corner (fillet radius r) at corner C, from A on one edge to B on
' the other, A and B being r from C. r = 0 leaves a sharp corner.
Private Sub Fillet(P As Collection, ByVal x1 As Double, ByVal y1 As Double, ByVal x2 As Double, _
                   ByVal y2 As Double, ByVal xc As Double, ByVal yc As Double)
    Dim ox As Double, oy As Double
    AddPt P, x1, y1
    If Abs(x1 - x2) < 0.000001 And Abs(y1 - y2) < 0.000001 Then Exit Sub
    ox = x1 + x2 - xc: oy = y1 + y2 - yc                 ' arc centre
    AddArcTo P, x2, y2, ox + (xc - ox) / Sqr(2), oy + (yc - oy) / Sqr(2)
End Sub

' Arc from the last point to (x, y) through (mx, my)
Private Sub AddArcTo(P As Collection, ByVal x As Double, ByVal y As Double, ByVal mx As Double, ByVal my As Double)
    Dim last As Variant
    last = P(P.Count)
    P.Remove P.Count
    P.Add Array(last(0), last(1), Array(mx, my))
    P.Add Array(x, y, Empty)
End Sub

' Revolves a closed profile (mm, x = radius, y = axial) about the axis as a
' separate body. firstBody: the first body of the part.
Private Function RevolveRing(model As Object, P As Collection, ByVal featName As String, _
                             ByVal firstBody As Boolean) As Object
    Dim sm As Object, segs() As Object, n As Integer, i As Integer, a As Variant, b As Variant
    Dim skFeat As Object, feat As Object, yMax As Double, am As Variant

    gStep = LCase(featName) & " profile"
    n = P.Count
    ' drop a closing point that repeats the first
    a = P(1): b = P(n)
    If Abs(a(0) - b(0)) < 0.000001 And Abs(a(1) - b(1)) < 0.000001 Then P.Remove n: n = n - 1
    ReDim segs(n - 1)
    For i = 1 To n
        a = P(i)
        If Abs(a(1)) > yMax Then yMax = Abs(a(1))
    Next i

    StartSketch model, GetBasePlane(model, 1)            ' Front Plane
    Set sm = model.SketchManager
    sm.CreateCenterLine 0, -(yMax + 1) * MM, 0, 0, (yMax + 1) * MM, 0
    For i = 1 To n
        a = P(i)
        b = P((i Mod n) + 1)
        If IsArray(a(2)) Then
            am = a(2)
            Set segs(i - 1) = sm.Create3PointArc(a(0) * MM, a(1) * MM, 0, b(0) * MM, b(1) * MM, 0, _
                                                 am(0) * MM, am(1) * MM, 0)
        Else
            Set segs(i - 1) = sm.CreateLine(a(0) * MM, a(1) * MM, 0, b(0) * MM, b(1) * MM, 0)
        End If
        If segs(i - 1) Is Nothing Then Err.Raise vbObjectError + 620, , "Could not draw the " & featName & " profile"
    Next i
    MergeCoincident model, segs

    gStep = LCase(featName) & " revolve"
    model.SketchManager.AddToDB = False
    model.SketchManager.InsertSketch True
    Set skFeat = model.FeatureByPositionReverse(0)
    model.ClearSelection2 True
    skFeat.Select2 False, 0
    ' FeatureRevolve2(SingleDir, IsSolid, IsThin, IsCut, ReverseDir, BothDirUpToSame,
    '   Dir1Type, Dir2Type, Dir1Angle, Dir2Angle, OffRev1, OffRev2, OffDist1, OffDist2,
    '   ThinType, Thin1, Thin2, Merge, UseFeatScope, UseAutoSelect)
    Set feat = model.FeatureManager.FeatureRevolve2(True, True, False, False, False, False, _
        0, 0, 2 * PI, 0, False, False, 0, 0, 0, 0, 0, firstBody, True, True)
    If feat Is Nothing Then Err.Raise vbObjectError + 621, , featName & " (revolve) failed"
    On Error Resume Next
    feat.Name = featName
    skFeat.Name = featName & " Sketch"
    On Error GoTo 0
    model.ClearSelection2 True
    Set RevolveRing = feat
End Function

' Balls: one revolved, then a circular pattern of that body about the
' bearing axis (Front / Right Plane intersection). If the pattern can't be
' made, the rest are revolved one by one so the part is still complete.
Private Sub Balls(model As Object, ByVal rPitch As Double, ByVal rb As Double, ByVal n As Integer)
    Dim seed As Object, ax As Object, body As Object, pat As Object, sd As Object, faces As Variant
    Dim fm As Object, i As Integer
    Set seed = BallAt(model, rPitch, 0, rb, "Ball")
    Paint seed, Array(0.82, 0.84, 0.88)
    If n < 2 Then Exit Sub

    gStep = "ball pattern"
    On Error Resume Next
    Set ax = BearingAxis(model)
    faces = seed.GetFaces
    If Not IsEmpty(faces) Then Set body = faces(0).GetBody
    If Not ax Is Nothing And Not body Is Nothing Then
        model.ClearSelection2 True
        ax.Select2 False, 1                                  ' mark 1 = pattern axis
        Set sd = model.SelectionManager.CreateSelectData
        sd.Mark = 256                                        ' mark 256 = bodies to pattern
        body.Select2 True, sd
        Set fm = model.FeatureManager
        Set pat = fm.FeatureCircularPattern5(n, 2 * PI, False, "NULL", False, True, False, False, _
                                             False, False, 1, 0, "NULL", False)
        If pat Is Nothing Then Set pat = fm.FeatureCircularPattern4(n, 2 * PI, False, "NULL", False, True, False)
    End If
    model.ClearSelection2 True
    On Error GoTo 0

    If pat Is Nothing Then
        For i = 1 To n - 1
            Paint BallAt(model, rPitch, 2 * PI * i / n, rb, "Ball " & (i + 1)), Array(0.82, 0.84, 0.88)
        Next i
    Else
        On Error Resume Next
        pat.Name = "Balls"
        On Error GoTo 0
        Paint pat, Array(0.82, 0.84, 0.88)
    End If
End Sub

' Reference axis along the bearing centre line (model Y)
Private Function BearingAxis(model As Object) As Object
    model.ClearSelection2 True
    GetBasePlane(model, 1).Select2 False, 0                  ' Front
    GetBasePlane(model, 3).Select2 True, 0                   ' Right
    If model.InsertAxis2(True) Then
        Set BearingAxis = model.FeatureByPositionReverse(0)
        BearingAxis.Name = "Bearing Axis"
    End If
    model.ClearSelection2 True
End Function

' One ball: a half circle on the Top Plane, revolved about its own diameter
Private Function BallAt(model As Object, ByVal rPitch As Double, ByVal ang As Double, _
                        ByVal rb As Double, ByVal featName As String) As Object
    Dim sm As Object, cx As Double, cy As Double, ux As Double, uy As Double
    Dim segs(1) As Object, skFeat As Object, feat As Object
    gStep = LCase(featName)
    cx = rPitch * Cos(ang): cy = rPitch * Sin(ang)
    ux = Cos(ang): uy = Sin(ang)                     ' radial
    StartSketch model, GetBasePlane(model, 2)        ' Top Plane
    Set sm = model.SketchManager
    sm.CreateCenterLine (cx - rb * ux) * MM, (cy - rb * uy) * MM, 0, (cx + rb * ux) * MM, (cy + rb * uy) * MM, 0
    Set segs(0) = sm.Create3PointArc((cx - rb * ux) * MM, (cy - rb * uy) * MM, 0, _
                                     (cx + rb * ux) * MM, (cy + rb * uy) * MM, 0, _
                                     (cx - rb * uy) * MM, (cy + rb * ux) * MM, 0)
    Set segs(1) = sm.CreateLine((cx + rb * ux) * MM, (cy + rb * uy) * MM, 0, (cx - rb * ux) * MM, (cy - rb * uy) * MM, 0)
    If segs(0) Is Nothing Or segs(1) Is Nothing Then Err.Raise vbObjectError + 622, , "Could not draw " & featName
    MergeCoincident model, segs
    model.SketchManager.AddToDB = False
    model.SketchManager.InsertSketch True
    Set skFeat = model.FeatureByPositionReverse(0)
    model.ClearSelection2 True
    skFeat.Select2 False, 0
    Set feat = model.FeatureManager.FeatureRevolve2(True, True, False, False, False, False, _
        0, 0, 2 * PI, 0, False, False, 0, 0, 0, 0, 0, False, True, True)
    If feat Is Nothing Then Err.Raise vbObjectError + 623, , featName & " (revolve) failed"
    On Error Resume Next
    feat.Name = featName
    skFeat.Name = featName & " Sketch"
    On Error GoTo 0
    model.ClearSelection2 True
    Set BallAt = feat
End Function

' All rollers in one feature: circles on the Top Plane, extruded mid-plane,
' each its own body
Private Function Rollers(model As Object, ByVal rPitch As Double, ByVal rr As Double, _
                         ByVal lw As Double, ByVal n As Integer) As Object
    Dim sm As Object, i As Integer, ang As Double, sk As Object, feat As Object
    gStep = "rollers"
    StartSketch model, GetBasePlane(model, 2)
    Set sm = model.SketchManager
    For i = 0 To n - 1
        ang = 2 * PI * i / n
        sm.CreateCircleByRadius rPitch * Cos(ang) * MM, rPitch * Sin(ang) * MM, 0, rr * MM
    Next i
    model.SketchManager.AddToDB = False
    model.SketchManager.InsertSketch True
    Set sk = model.FeatureByPositionReverse(0)
    model.ClearSelection2 True
    sk.Select2 False, 0
    ' End condition 6 = mid plane; Merge False = one body per roller
    Set feat = model.FeatureManager.FeatureExtrusion2(True, False, False, _
        6, 0, lw * MM, 0, False, False, False, False, 0, 0, _
        False, False, False, False, False, True, True, 0, 0, False)
    If feat Is Nothing Then Err.Raise vbObjectError + 624, , "Rollers (extrude) failed"
    On Error Resume Next
    feat.Name = "Rollers"
    sk.Name = "Rollers Sketch"
    On Error GoTo 0
    model.ClearSelection2 True
    Set Rollers = feat
End Function

' Colour the bodies a feature made (balls, rollers, shields, seals), fully
' opaque. Set on each body and each face, not on the feature: a feature-level
' appearance on a multi-body extrude (the rollers) can show see-through.
Private Sub Paint(feat As Object, rgb3 As Variant)
    Dim faces As Variant, i As Long, v(8) As Double, body As Object, done As String, key As String
    If feat Is Nothing Then Exit Sub
    On Error Resume Next
    ' R, G, B, ambient, diffuse, specular, shininess, transparency (0 = opaque), emission
    v(0) = rgb3(0): v(1) = rgb3(1): v(2) = rgb3(2)
    v(3) = 1: v(4) = 1: v(5) = 0.6: v(6) = 0.5: v(7) = 0: v(8) = 0
    faces = feat.GetFaces
    If IsEmpty(faces) Then Exit Sub
    For i = LBound(faces) To UBound(faces)
        Set body = faces(i).GetBody
        If Not body Is Nothing Then
            key = "|" & body.Name & "|"
            If InStr(done, key) = 0 Then
                body.MaterialPropertyValues2(2, Nothing) = v       ' all configurations
                done = done & key
            End If
        End If
        faces(i).MaterialPropertyValues = v
    Next i
End Sub

'-------------------------------------------------------------------------------
' Mate references
'   "Shaft"   = bore (concentric) + inner ring / shaft washer side face
'   "Housing" = outside diameter (concentric) + outer ring / housing washer face
' Faces are anti-aligned (face to face against a shoulder). Never stops the
' part being built.
'-------------------------------------------------------------------------------
Private Sub AddMateRefs(model As Object, ByVal t As Integer, sp As BSpec)
    Dim bore As Object, od As Object, fShaft As Object, fHouse As Object, h As Double, feat As Object
    gStep = "mate references"
    On Error Resume Next
    h = sp.wid / 2
    Set bore = FindCylFace(model, sp.dBore / 2)
    Set od = FindCylFace(model, sp.dOut / 2)
    If t = BT_THRUST And Not gOpt.Envelope Then
        Set fShaft = FindAxialFace(model, -h, True)
        Set fHouse = FindAxialFace(model, h, False)
    Else
        Set fShaft = FindAxialFace(model, -h, True)
        Set fHouse = FindAxialFace(model, -h, False)
    End If
    If Not bore Is Nothing Then
        model.ClearSelection2 True
        Set feat = model.FeatureManager.InsertMateReference2("Shaft", bore, swMateReferenceType_default, _
            swMateReferenceAlignment_Any, False, fShaft, swMateReferenceType_default, _
            swMateReferenceAlignment_AntiAligned, False, Nothing, swMateReferenceType_default, _
            swMateReferenceAlignment_Any)
    End If
    If Not od Is Nothing Then
        model.ClearSelection2 True
        Set feat = model.FeatureManager.InsertMateReference2("Housing", od, swMateReferenceType_default, _
            swMateReferenceAlignment_Any, False, fHouse, swMateReferenceType_default, _
            swMateReferenceAlignment_AntiAligned, False, Nothing, swMateReferenceType_default, _
            swMateReferenceAlignment_Any)
    End If
    model.ClearSelection2 True
End Sub

' Largest cylindrical face of radius r (mm)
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

' Flat face square to the axis at y (mm). innermost True: the one nearest
' the bore, else the one reaching furthest out.
Private Function FindAxialFace(model As Object, ByVal y As Double, ByVal innermost As Boolean) As Object
    Dim bodies As Variant, faces As Variant, b As Long, i As Long, srf As Object, p As Variant, bx As Variant
    Dim ext As Double, best As Double
    best = IIf(innermost, 1E+30, -1)
    bodies = model.GetBodies2(0, False)
    If IsEmpty(bodies) Then Exit Function
    For b = LBound(bodies) To UBound(bodies)
        faces = bodies(b).GetFaces
        For i = LBound(faces) To UBound(faces)
            Set srf = faces(i).GetSurface
            If srf.IsPlane Then
                p = srf.PlaneParams                   ' normal xyz, point xyz
                If Abs(Abs(p(1)) - 1) < 0.000001 And Abs(p(4) - y * MM) < 0.0000001 Then
                    bx = faces(i).GetBox
                    ext = MaxAbs(bx(0), bx(2), bx(3), bx(5))
                    If (innermost And ext < best) Or (Not innermost And ext > best) Then
                        best = ext: Set FindAxialFace = faces(i)
                    End If
                End If
            End If
        Next i
    Next b
End Function

Private Function MaxAbs(ByVal a As Double, ByVal b As Double, ByVal c As Double, ByVal d As Double) As Double
    MaxAbs = Abs(a)
    If Abs(b) > MaxAbs Then MaxAbs = Abs(b)
    If Abs(c) > MaxAbs Then MaxAbs = Abs(c)
    If Abs(d) > MaxAbs Then MaxAbs = Abs(d)
End Function

'===============================================================================
' Properties & naming
'===============================================================================
Private Sub ApplyProperties(model As Object, ByVal t As Integer, sp As BSpec)
    Dim cpm As Object, matName As String, matDb As String
    Set cpm = model.Extension.CustomPropertyManager("")
    cpm.Add3 "Description", 30, Description(t, sp), 2
    cpm.Add3 "Standard", 30, IIf(gOpt.Custom, "Custom (based on " & StdName(t) & ")", StdName(t)), 2
    cpm.Add3 "Designation", 30, FullDesig(t, sp), 2
    cpm.Add3 "Type", 30, BTypeName(t), 2
    cpm.Add3 "Bore", 30, Fmt(sp.dBore), 2
    cpm.Add3 "OutsideDiameter", 30, Fmt(sp.dOut), 2
    cpm.Add3 IIf(t = BT_THRUST, "Height", "Width"), 30, Fmt(sp.wid), 2
    cpm.Add3 "CornerRadius", 30, Fmt(sp.r), 2
    cpm.Add3 "Tolerance", 30, TolName(t), 2
    If t = BT_DEEP Then cpm.Add3 "Seals", 30, Choose(gOpt.Seal + 1, "Open", "2Z (shields)", "2RS (seals)"), 2
    If gOpt.Envelope Then
        cpm.Add3 "Model", 30, "Simplified envelope", 2
    Else
        cpm.Add3 "Model", 30, "Full (internal design representative)", 2
        cpm.Add3 IIf(t = BT_NU, "RollerDiameter", "BallDiameter"), 30, Fmt(sp.dw), 2
        cpm.Add3 IIf(t = BT_NU, "RollerCount", "BallCount"), 30, CStr(sp.nz), 2
        If t = BT_NU Then cpm.Add3 "RollerLength", 30, Fmt(sp.lw), 2
    End If
    cpm.Add3 "PartNo", 30, FileStem(t, sp), 2

    On Error Resume Next
    model.SetMaterialPropertyName2 "", MATERIAL_DB, gOpt.Material
    matName = "?"
    matName = model.GetMaterialPropertyName2("", matDb)
    If matName <> "?" And LCase(matName) <> LCase(gOpt.Material) Then
        gMatWarn = "Material " & Chr(34) & gOpt.Material & Chr(34) & " wasn't found in the SOLIDWORKS " & _
                   "Materials library, so no material was applied. Check the exact name (Edit Material)."
    End If
    On Error GoTo 0
End Sub

' 6204-2Z, 6204-2RS, 7204 B, NU 204, 51204
Private Function FullDesig(ByVal t As Integer, sp As BSpec) As String
    FullDesig = sp.Desig
    If t = BT_DEEP Then
        If gOpt.Seal = SEAL_2Z Then FullDesig = FullDesig & "-2Z"
        If gOpt.Seal = SEAL_2RS Then FullDesig = FullDesig & "-2RS"
    End If
End Function

Private Function Description(ByVal t As Integer, sp As BSpec) As String
    Description = DescName(t) & " " & FullDesig(t, sp) & " " & FmtLen(sp.dBore) & "x" & FmtLen(sp.dOut) & _
                  "x" & FmtLen(sp.wid)
    If gOpt.Envelope Then Description = Description & " (SIMPLIFIED)"
    If gOpt.Custom Then Description = Description & " (CUSTOM)"
End Function

' 6204-2Z, 7204-B, NU204, 51204 (+ _SIMPLE, _CUSTOM)
Private Function FileStem(ByVal t As Integer, sp As BSpec) As String
    FileStem = Replace(Replace(FullDesig(t, sp), "NU ", "NU"), " B", "-B")
    If gOpt.Envelope Then FileStem = FileStem & "_SIMPLE"
    If gOpt.Custom Then FileStem = FileStem & "_CUSTOM"
End Function

Private Sub SetMaterialLink(model As Object)
    Dim fname As String, errs As Long, warns As Long
    gStep = "material property (the part is already saved)"
    fname = Mid(model.GetPathName, InStrRev(model.GetPathName, "\") + 1)
    If fname = "" Then Exit Sub
    model.Extension.CustomPropertyManager("").Add3 "Material", 30, """SW-Material@" & fname & """", 2
    model.Save3 1, errs, warns
End Sub

'===============================================================================
' Helpers (shared style with FastenerGenerator)
'===============================================================================
Private Function GetPartTemplate() As String
    Dim tpl As String
    If TemplateOK(gTemplate) Then GetPartTemplate = gTemplate: Exit Function
    tpl = BG_Template()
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
    gStep = gStep & " (sketch)"
    If plane Is Nothing Then Err.Raise vbObjectError + 612, , "Base plane not found in template"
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

Private Function FmtLen(ByVal x As Double) As String
    FmtLen = Replace(Format(x, "0.##"), ",", ".")
    If Right(FmtLen, 1) = "." Then FmtLen = Left(FmtLen, Len(FmtLen) - 1)
End Function
