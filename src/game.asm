; ===============================================================
;  FLAPPY BIRD - Super Nintendo / Super Famicom
;  LoROM, 128KB ROM, 2KB battery SRAM (high score)
;  Code in bank 0, graphics in banks 1-2
;  Convention: A 8-bit, X/Y 16-bit unless stated otherwise
; ===============================================================

; ---------------- hardware registers ----------------
INIDISP  = $2100
OBSEL    = $2101
OAMADDL  = $2102
OAMADDH  = $2103
BGMODE   = $2105
BG1SC    = $2107
BG2SC    = $2108
BG3SC    = $2109
BG12NBA  = $210B
BG34NBA  = $210C
BG1HOFS  = $210D
BG2HOFS  = $210F
VMAIN    = $2115
VMADDL   = $2116
CGADD    = $2121
TM       = $212C
CGWSEL   = $2130
CGADSUB  = $2131
COLDATA  = $2132
WMADDL   = $2181
WMADDM   = $2182
WMADDH   = $2183
NMITIMEN = $4200
WRIO     = $4201
MDMAEN   = $420B
HDMAEN   = $420C
MEMSEL   = $420D
APUIO0   = $2140
APUIO1   = $2141
APUIO2   = $2142
APUIO3   = $2143
RDNMI    = $4210
HVBJOY   = $4212
JOY1L    = $4218
DMAP0    = $4300
BBAD0    = $4301
A1T0L    = $4302
A1B0     = $4304
DAS0L    = $4305

; ---------------- direct page variables ----------------
frameDone  = $00
nmiReady   = $01
brightness = $02
state      = $03
frameCount = $04   ; word
joy        = $06   ; word
joyPrev    = $08   ; word
joyPress   = $0A   ; word, buttons newly pressed
scrollSub  = $0C
colPending = $0D
scrollX    = $0E   ; word, world scroll in pixels
nextCol    = $10   ; word, next world column to draw
colVram    = $12   ; word
birdY      = $14   ; word, 8.8 fixed (high byte = pixel)
velY       = $16   ; word, 8.8 signed
birdX      = $18
wingTimer  = $19
textDirty  = $1A
coldata    = $1B   ; white flash intensity
rng        = $1C   ; word
score      = $1E   ; word
best       = $20   ; word
lastPipe   = $22   ; word
tmp        = $24   ; word
tmp2       = $26   ; word
txtPos     = $28   ; word
txtAttr    = $2A   ; word
txtBase    = $2C   ; word
txtBig     = $2E   ; word
numVal     = $30   ; word
txtRow     = $32   ; word
digits     = $34   ; 4 words
txtModeV   = $3C
timer      = $3D
newBest    = $3E
nmiTmp     = $40   ; word (NMI only)
bodyT      = $42   ; word
capAT      = $44   ; word
capBT      = $46   ; word
gapRow     = $48   ; word
pipeGap    = $50   ; 8 bytes, gap row per pipe slot ($FF = no pipe)
sfxMask    = $58   ; voices to key on this frame
sfxCount   = $59   ; command counter sent to the APU
song       = $5A   ; value last sent on $2142
apuImage   = $5B   ; audio image currently loaded ($FF = none)
apuRunning = $5C   ; our driver is running (can be asked to reload)
apuKick    = $5D
apuLen     = $5E   ; word
apuPtr     = $60   ; 3 bytes
musicSel   = $63   ; 0 = random, 1-3 chiptunes, 4.. user tracks
curMusic   = $64   ; music currently playing
selTimer   = $65   ; frames until the title-screen selection is loaded
cursor     = $66   ; main menu item
skin       = $67   ; 0 classic, 1 silver, 2 sancto, 3 metal, 4 blood
diff       = $68   ; 0 easy, 1 medium, 2 hard
cheatOn    = $69   ; secret code active (everything unlocked)
cheatSeen  = $6A   ; show the cheat checkbox in the menu
unlocked   = $6B   ; skins earned: bit 1-4
codeIdx    = $6C   ; progress through the secret code
msgTimer   = $6D   ; frames left for the "PARABENS" message
hundredCnt = $6E   ; points since the last message
speedSub   = $6F   ; scroll speed (sub-pixels per frame)
gapRange   = $70   ; number of possible gap positions
menuItems  = $71   ; visible menu items (4 or 5)
gapLenW    = $72   ; word, gap height in tiles
gapLen1    = $74   ; word, gap height + 1
gapPx      = $76   ; word, gap height in pixels
newUnlock  = $78   ; skins unlocked in the last game
menuI      = $79   ; menu drawing loop counter

; SRAM ($70:0000): 0-1 "FB", 2-3 best (medium), 4-5 ~best, 6 boot count, 7 music,
;   8 unlocked skins, 9 skin, 10 difficulty, 11 cheat, 12-13 best easy, 14-15 best hard, 16 = $20 (v2 data present)

colBuf     = $0300 ; 24 tilemap words for one column
oamBuf     = $0800 ; 544 bytes OAM shadow
oamHi      = $0A00
textBuf    = $1000 ; 32x32 BG3 tilemap shadow

; ---------------- constants ----------------
ST_TITLE  = 0
ST_READY  = 1
ST_PLAY   = 2
ST_DYING  = 3
ST_OVER   = 4
GRAV      = $0038
FLAP      = $FC80
MAXV      = $0600
GROUND_Y  = 178
FLAP_MASK = $C8C0  ; B, Y, Up, A, X
START_BTN = $1000
ANY_BTN   = $D8C0
SFX_FLAP  = $01
SFX_POINT = $02
SFX_HIT   = $04

; ===============================================================
.bank 0
.org $8000
.a8
.i8

Reset:
    sei
    clc
    xce                 ; native mode
    rep #$38            ; A/X/Y 16-bit, binary mode
    ldx #$1FFF
    txs
    lda #$0000
    tcd
    sep #$20
    lda #$00
    pha
    plb
    lda #$80
    sta INIDISP
    stz NMITIMEN
    stz HDMAEN
    stz MEMSEL

    ; clear low WRAM $0000-$1FFF
    stz WMADDL
    stz WMADDM
    stz WMADDH
    lda #$08
    sta DMAP0
    lda #$80
    sta BBAD0
    ldx #ZeroByte
    stx A1T0L
    stz A1B0
    ldx #$2000
    stx DAS0L
    lda #$01
    sta MDMAEN

    jsr InitRegs

    ; clear all VRAM
    lda #$80
    sta VMAIN
    ldx #$0000
    stx VMADDL
    lda #$09
    sta DMAP0
    lda #$18
    sta BBAD0
    ldx #ZeroByte
    stx A1T0L
    stz A1B0
    ldx #$0000
    stx DAS0L
    lda #$01
    sta MDMAEN

    ; palette
    stz CGADD
    stz DMAP0
    lda #$22
    sta BBAD0
    ldx #Palette & $FFFF
    stx A1T0L
    lda #Palette >> 16
    sta A1B0
    ldx #512
    stx DAS0L
    lda #$01
    sta MDMAEN

    ; graphics
    ldx #$0000
    stx tmp
    ldx #Bg1Tiles & $FFFF
    ldy #Bg1Tiles_end - Bg1Tiles
    lda #Bg1Tiles >> 16
    jsr DmaVram

    ldx #$1000
    stx tmp
    ldx #Bg2Tiles & $FFFF
    ldy #Bg2Tiles_end - Bg2Tiles
    lda #Bg2Tiles >> 16
    jsr DmaVram

    ldx #$4000
    stx tmp
    ldx #Bg3Tiles & $FFFF
    ldy #Bg3Tiles_end - Bg3Tiles
    lda #Bg3Tiles >> 16
    jsr DmaVram

    ldx #$6000
    stx tmp
    ldx #SprTiles & $FFFF
    ldy #SprTiles_end - SprTiles
    lda #SprTiles >> 16
    jsr DmaVram

    ldx #$5000
    stx tmp
    ldx #Bg1Map & $FFFF
    ldy #4096
    lda #Bg1Map >> 16
    jsr DmaVram

    ldx #$5800
    stx tmp
    ldx #Bg2Map & $FFFF
    ldy #2048
    lda #Bg2Map >> 16
    jsr DmaVram

    ; PPU setup
    lda #$09            ; mode 1, BG3 on top
    sta BGMODE
    lda #$51            ; BG1 map $5000, 64x32
    sta BG1SC
    lda #$58            ; BG2 map $5800
    sta BG2SC
    lda #$5C            ; BG3 map $5C00
    sta BG3SC
    lda #$10            ; BG1 tiles $0000, BG2 tiles $1000
    sta BG12NBA
    lda #$04            ; BG3 tiles $4000
    sta BG34NBA
    lda #$03            ; sprites 8x8/16x16 at $6000
    sta OBSEL
    lda #$17            ; BG1 BG2 BG3 OBJ on main screen
    sta TM
    stz CGWSEL
    lda #$3F            ; add fixed colour (used for the hit flash)
    sta CGADSUB
    lda #$E0
    sta COLDATA

    jsr InitOam
    jsr LoadBest

    ; boot counter in SRAM gives every power-on a different random seed
    lda $700006
    inc a
    sta $700006
    sta rng
    eor #$A5
    ora #$01
    sta rng+1
    jsr LoadSettings
    lda #$FF
    sta apuImage
    stz apuRunning
    stz curMusic

    rep #$20
    lda #33
    sta nextCol
    lda #$FFFF
    sta pipeGap
    sta pipeGap+2
    sta pipeGap+4
    sta pipeGap+6
    sep #$20

    lda #ST_TITLE
    sta state
    stz cursor
    jsr DrawMenu
    jsr MenuBird
    jsr UpdateBirdSprite
    jsr ApplyMusic      ; uploads the sound driver + chosen music

    stz brightness
    lda #$81            ; NMI + auto joypad
    sta NMITIMEN
    jsr FadeIn

MainLoop:
    jsr WaitFrame
    rep #$20
    inc frameCount
    sep #$20
    jsr Dispatch
    jsr UpdateBirdSprite
    jsr UpdateFlash
    lda sfxMask
    beq @nosfx
    sta APUIO1          ; voice mask first, then the new counter
    inc sfxCount
    lda sfxCount
    sta APUIO0
    stz sfxMask
@nosfx:
    rep #$20
    stz joyPress
    sep #$20
    bra MainLoop

; ===============================================================
;  Init helpers
; ===============================================================
.a8
.i16
InitRegs:
    lda #$80
    sta INIDISP
    ldx #$2101
@l1:
    stz.w $0000,x
    inx
    cpx #$210D
    bne @l1
@l2:
    stz.w $0000,x       ; scroll registers are write-twice
    stz.w $0000,x
    inx
    cpx #$2115
    bne @l2
    lda #$80
    sta VMAIN
    stz $2116
    stz $2117
    stz $211A
    ldx #$2123
@l3:
    stz.w $0000,x
    inx
    cpx #$2134
    bne @l3
    stz NMITIMEN
    lda #$FF
    sta WRIO
    ldx #$4202
@l4:
    stz.w $0000,x
    inx
    cpx #$420E
    bne @l4
    rts

; tmp = VRAM word address, X = source, A = source bank, Y = length
DmaVram:
    sta A1B0
    stx A1T0L
    sty DAS0L
    ldx tmp
    stx VMADDL
    lda #$80
    sta VMAIN
    lda #$01
    sta DMAP0
    lda #$18
    sta BBAD0
    lda #$01
    sta MDMAEN
    rts

; ===============================================================
;  Audio
; ===============================================================
; Upload a block list through the IPL boot ROM, then run the driver.
; X = list in bank 0: { dest(2), length(2), source(3) } ..., { exec(2), 0(2) }
ApuUpload:
    rep #$20
@w:
    lda APUIO0
    cmp #$BBAA          ; IPL ready signature
    bne @w
    sep #$20
    lda #$CC
    sta apuKick
@blk:
    rep #$20
    lda.w $0000,x
    sta APUIO2          ; destination (or entry point)
    lda.w $0002,x
    sta apuLen
    beq @exec
    lda.w $0004,x
    sta apuPtr
    sep #$20
    lda.w $0006,x
    sta apuPtr+2
    lda #$01
    sta APUIO1
    lda apuKick
    sta APUIO0
@wk:
    cmp APUIO0
    bne @wk
    phx
    ldy #$0000
@lp:
    lda [apuPtr],y
    sta APUIO1
    tya
    sta APUIO0
@wb:
    cmp APUIO0
    bne @wb
    iny
    cpy apuLen
    bne @lp
    tya                 ; next kick = last index + 2, never 0
    inc a
    bne @k1
    inc a
@k1:
    sta apuKick
    plx
    rep #$20
    txa
    clc
    adc #$0007          ; next 7-byte entry
    tax
    sep #$20
    bra @blk
@exec:
    sep #$20
    stz APUIO1          ; 0 = execute
    lda apuKick
    cmp #$AA            ; never leave $AA on port 0 (looks like the IPL signature)
    bne @k2
    inc a
@k2:
    sta APUIO0
@we:
    cmp APUIO0
    bne @we
@wr:
    lda APUIO3          ; wait for the driver's ready flag
    cmp #$5A
    bne @wr
    rts

; A = image (0 = chiptunes, 1..N = user track). Reloads the APU.
LoadImage:
    sta apuImage
    lda apuRunning
    beq @ipl
    stz APUIO1          ; harmless sfx command
    stz APUIO0
    lda #$A5            ; ask the driver to return to the IPL boot ROM
    sta APUIO3
@ipl:
    rep #$20
    lda apuImage
    and #$00FF
    asl a
    tax
    lda.w ApuLists,x
    tax
    sep #$20
    jsr ApuUpload
    lda #$01
    sta apuRunning
    stz sfxCount
    rts

SetSong:
    sta song
    sta APUIO2
    rts

; plays the music chosen by musicSel. Options: 0 random, 1 bird theme, 2-4 chiptunes,
; 5-8 bird themes (need that bird), 9.. user tracks
ApplyMusic:
    lda musicSel
    cmp #$01
    bne @n1
    lda skin            ; bird theme: classic -> chiptune 1, others -> their own theme
    beq @classic
    clc
    adc #$04
    bra @play
@classic:
    lda #$02
    bra @play
@n1:
    cmp #$00
    bne @play
@rnd:
    jsr AdvanceRng
    lda rng
    eor rng+1
    and #$1F
    cmp #MUSIC_OPTS
    bcs @rnd
    cmp #$02
    bcc @rnd
    cmp curMusic
    beq @rnd
    jsr MusicAvail
    bcc @rnd
@play:
    sta curMusic
    cmp #$09
    bcs @track
    dec a               ; options 2-8 -> songs 1-7
    pha
    lda apuImage
    beq @loaded
    lda #$00
    jsr LoadImage
@loaded:
    pla
    jmp SetSong
@track:
    sec
    sbc #$08            ; image 1..N
    cmp apuImage
    beq @tl
    jsr LoadImage
@tl:
    lda #$80
    jmp SetSong

; A = music option. Carry set if it can be chosen. A is kept.
MusicAvail:
    cmp #$05
    bcc @yes
    cmp #$09
    bcs @yes
    pha
    sec
    sbc #$04            ; bird 1..4
    jsr SkinAvail
    pla
    rts
@yes:
    sec
    rts

; A = bird. Carry set if unlocked (or the cheat is on). A is kept.
SkinAvail:
    sta tmp
    cmp #$00
    beq @yes
    lda cheatOn
    bne @yes
    rep #$20
    lda tmp
    and #$00FF
    tax
    sep #$20
    lda SkinBitTab,x
    and unlocked
    beq @no
@yes:
    lda tmp
    sec
    rts
@no:
    lda tmp
    clc
    rts

; ---------------- settings in SRAM ----------------
LoadSettings:
    lda $700010
    cmp #$20
    beq @have
    lda #$00            ; first boot of this version: defaults
    sta $700008
    sta $700009
    sta $70000B
    sta $70000C
    sta $70000D
    sta $70000E
    sta $70000F
    lda #$01
    sta $70000A
    lda #$20
    sta $700010
@have:
    lda $700007
    cmp #MUSIC_OPTS
    bcc @m
    lda #$00
@m:
    sta musicSel
    lda $700008
    and #$1E
    sta unlocked
    lda $70000B
    and #$01
    sta cheatOn
    sta cheatSeen
    lda $70000A
    cmp #$03
    bcc @d
    lda #$01
@d:
    sta diff
    lda $700009
    cmp #$05
    bcs @s0
    jsr SkinAvail
    bcs @s
@s0:
    lda #$00
@s:
    sta skin
    lda musicSel
    jsr MusicAvail
    bcs @mo
    stz musicSel
@mo:
    jmp SetDifficulty

SaveSettings:
    lda musicSel
    sta $700007
    lda unlocked
    sta $700008
    lda skin
    sta $700009
    lda diff
    sta $70000A
    lda cheatOn
    sta $70000B
    rts

; best score of the current difficulty -> best
LoadDiffBest:
    rep #$20
    lda diff
    and #$00FF
    asl a
    tax
    lda DiffBestOff,x
    tax
    lda $700000,x
    cmp #10000
    bcc @ok
    lda #$0000
@ok:
    sta best
    sep #$20
    rts

SaveDiffBest:
    rep #$20
    lda diff
    and #$00FF
    asl a
    tax
    lda DiffBestOff,x
    tax
    lda best
    sta $700000,x
    sep #$20
    lda diff
    cmp #$01
    bne @x
    jsr SaveBest        ; medium also keeps the checked copy
@x:
    rts

; scroll speed and pipe gap for the chosen difficulty
SetDifficulty:
    rep #$20
    lda diff
    and #$00FF
    tax
    sep #$20
    lda SpeedTab,x
    sta speedSub
    lda RangeTab,x
    sta gapRange
    rep #$20
    lda GapTab,x
    and #$00FF
    sta gapLenW
    inc a
    sta gapLen1
    dec a
    asl a
    asl a
    asl a
    sta gapPx
    sep #$20
    rts

; ---------------- main menu ----------------
DrawMenu:
    jsr ClearText
    ldx #StrTitle1
    jsr DrawStr
    ldx #StrTitle2
    jsr DrawStr
    ldx #StrSub
    jsr DrawStr
    ldx #StrCredit
    jsr DrawStr
    lda cheatSeen
    beq @four
    lda #$05
    bra @n
@four:
    lda #$04
@n:
    sta menuItems
    lda cursor
    cmp menuItems
    bcc @cok
    stz cursor
@cok:
    stz menuI
@lab:
    lda menuI
    cmp cursor
    bne @plain
    ldx #LabelSelTab
    bra @dl
@plain:
    ldx #LabelTab
@dl:
    jsr DrawFromTab
    inc menuI
    lda menuI
    cmp menuItems
    bne @lab
    lda #$00
@arr:
    sta menuI
    ldx #ArrowTab
    jsr DrawFromTab
    lda menuI
    inc a
    cmp #$06
    bne @arr
    lda musicSel
    ldx #MusicNames
    jsr DrawRec16
    lda diff
    ldx #DiffNames
    jsr DrawRec16
    lda skin
    ldx #SkinNames
    jsr DrawRec16
    lda cheatSeen
    beq @hint
    lda cheatOn
    ldx #CheatNames
    jsr DrawRec16
@hint:
    lda cheatOn
    beq @h1
    ldx #StrHintCheat
    jmp DrawStr
@h1:
    lda #$01
@hl:
    sta menuI
    jsr SkinAvail
    bcc @found
    lda menuI
    inc a
    cmp #$05
    bne @hl
    ldx #StrHintAll
    jmp DrawStr
@found:
    lda menuI
    dec a
    ldx #HintTab
    jmp DrawFromTab

; A = index, X = table of record pointers
DrawFromTab:
    stx tmp2
    rep #$20
    and #$00FF
    asl a
    clc
    adc tmp2
    tax
    lda.w $0000,x
    tax
    sep #$20
    jmp DrawStr

; A = index, X = table of 16-byte records
DrawRec16:
    stx tmp2
    rep #$20
    and #$00FF
    asl a
    asl a
    asl a
    asl a
    clc
    adc tmp2
    tax
    sep #$20
    jmp DrawStr

; the bird is the menu cursor
MenuBird:
    lda #$04
    sta birdX
    rep #$20
    lda cursor
    and #$00FF
    tax
    sep #$20
    lda MenuRowY,x
    jmp BobBird

PreviewMusic:
    ldx #StrLoading
    jsr DrawStr
    jsr WaitFrame
    jsr ApplyMusic
    jmp DrawMenu

InitOam:
    rep #$20
    ldx #$0000
@l:
    lda #$F000          ; x=0, y=240 (off screen)
    sta oamBuf,x
    lda #$0000
    sta oamBuf+2,x
    inx
    inx
    inx
    inx
    cpx #$0200
    bne @l
    ldx #$001E
@h:
    stz oamHi,x
    dex
    dex
    bpl @h
    sep #$20
    lda #$02            ; sprite 0 (bird) is 16x16
    sta oamHi
    rts

; ---------------- SRAM high score ----------------
LoadBest:
    rep #$20
    lda $700000
    cmp #$4246          ; "FB"
    bne @bad
    lda $700002
    eor #$FFFF
    cmp $700004
    bne @bad
    lda $700002
    cmp #10000
    bcs @bad
    sta best
    sep #$20
    rts
@bad:
    .a16
    stz best
    sep #$20
    jsr SaveBest
    rts

SaveBest:
    rep #$20
    lda #$4246
    sta $700000
    lda best
    sta $700002
    eor #$FFFF
    sta $700004
    sep #$20
    rts

; ===============================================================
;  Frame / fade helpers
; ===============================================================
WaitFrame:
    lda #$01
    sta nmiReady
    stz frameDone
@w:
    lda frameDone
    bne @d
    wai
    bra @w
@d:
    rts

FadeIn:
    stz brightness
@l:
    jsr WaitFrame
    lda brightness
    inc a
    sta brightness
    cmp #$0F
    bne @l
    jsr WaitFrame
    rep #$20
    stz joyPress
    sep #$20
    rts

FadeOut:
@l:
    jsr WaitFrame
    lda brightness
    and #$0F
    beq @d
    dec a
    sta brightness
    bra @l
@d:
    rts

; ===============================================================
;  State machine
; ===============================================================
Dispatch:
    rep #$20
    lda state
    and #$00FF
    asl a
    tax
    sep #$20
    jmp (StateTab,x)

StateTab:
    .dw TitleUpdate, ReadyUpdate, PlayUpdate, DyingUpdate, OverUpdate

; ---------------- title ----------------
TitleUpdate:
    jsr AdvanceRng
    jsr ScrollWorld
    jsr MenuBird
    jsr CheckCode
    bcc @nc
    rts
@nc:
    rep #$20
    lda joyPress
    and #START_BTN
    sep #$20
    beq @ns
    jmp StartGame
@ns:
    rep #$20
    lda joyPress
    and #$0800          ; up
    sep #$20
    beq @nu
    lda cursor
    bne @u1
    lda menuItems
@u1:
    dec a
    sta cursor
    jsr DrawMenu
@nu:
    rep #$20
    lda joyPress
    and #$0400          ; down
    sep #$20
    beq @nd
    lda cursor
    inc a
    cmp menuItems
    bcc @d1
    lda #$00
@d1:
    sta cursor
    jsr DrawMenu
@nd:
    rep #$20
    lda joyPress
    and #$0100          ; right
    sep #$20
    beq @nr
    lda #$01
    jsr MenuChange
@nr:
    rep #$20
    lda joyPress
    and #$0200          ; left
    sep #$20
    beq @nl
    lda #$FF
    jsr MenuChange
@nl:
    rep #$20
    lda joyPress
    and #$0080          ; A
    sep #$20
    beq @na
    lda cursor
    bne @a1
    jmp StartGame
@a1:
    lda #$01
    jsr MenuChange
@na:
    lda selTimer
    beq @r
    dec selTimer
    bne @r
    jsr PreviewMusic
@r:
    rts

; A = +1 / -1: change the value of the menu item under the cursor
MenuChange:
    sta tmp2
    lda cursor
    cmp #$01
    beq @music
    cmp #$02
    beq @diff
    cmp #$03
    beq @skin
    cmp #$04
    beq @cheat
    rts
@music:
    lda musicSel
@ml:
    clc
    adc tmp2
    bpl @m1
    lda #MUSIC_OPTS-1
@m1:
    cmp #MUSIC_OPTS
    bcc @m2
    lda #$00
@m2:
    jsr MusicAvail
    bcc @ml
    sta musicSel
    lda #40             ; load after the choice settles
    sta selTimer
    bra @done
@diff:
    lda diff
    clc
    adc tmp2
    bpl @d1
    lda #$02
@d1:
    cmp #$03
    bcc @d2
    lda #$00
@d2:
    sta diff
    bra @done
@skin:
    lda skin
@sl:
    clc
    adc tmp2
    bpl @s1
    lda #$04
@s1:
    cmp #$05
    bcc @s2
    lda #$00
@s2:
    jsr SkinAvail
    bcc @sl
    sta skin
    lda musicSel
    cmp #$01            ; "bird theme" follows the bird
    bne @done
    lda #40
    sta selTimer
    bra @done
@cheat:
    lda cheatOn
    eor #$01
    sta cheatOn
    bne @done
    lda skin            ; cheat off: drop what is no longer unlocked
    jsr SkinAvail
    bcs @c1
    stz skin
@c1:
    lda musicSel
    jsr MusicAvail
    bcs @done
    stz musicSel
    lda #40
    sta selTimer
@done:
    jsr SaveSettings
    jsr SetDifficulty
    jmp DrawMenu

; secret code on the main menu: UP UP DOWN DOWN LEFT RIGHT LEFT RIGHT B A
; carry set when the code was just completed (that press is consumed)
CheckCode:
    rep #$20
    lda joyPress
    beq @none
    pha
    lda codeIdx
    and #$00FF
    asl a
    tax
    pla
    cmp CodeSeq,x
    beq @match
    sep #$20
    stz codeIdx
    rep #$20
    cmp CodeSeq         ; a wrong press may start the code again
    bne @none
    sep #$20
    lda #$01
    sta codeIdx
    clc
    rts
@match:
    sep #$20
    inc codeIdx
    lda codeIdx
    cmp #10
    bne @no
    stz codeIdx
    lda #$01
    sta cheatOn
    sta cheatSeen
    lda #SFX_POINT
    tsb sfxMask
    jsr SaveSettings
    jsr DrawMenu
    sec
    rts
@none:
    sep #$20
@no:
    clc
    rts

StartGame:
    lda selTimer
    beq @go
    stz selTimer
    jsr PreviewMusic
@go:
    jsr SaveSettings
    jsr SetDifficulty
    jsr LoadDiffBest
    jmp EnterReady

EnterReady:
    jsr ClearText
    ldx #StrGetReady
    jsr DrawStr
    ldx #StrTapToFlap
    jsr DrawStr
    lda #64
    sta birdX
    lda #ST_READY
    sta state
    rts

; ---------------- get ready ----------------
ReadyUpdate:
    jsr AdvanceRng
    jsr ScrollWorld
    lda #96
    jsr BobBird
    rep #$20
    lda joyPress
    and #FLAP_MASK
    sep #$20
    beq @r
    jsr ClearText
    stz hundredCnt
    stz msgTimer
    rep #$20
    stz score
    lda #FLAP
    sta velY
    jsr CurPipeQ
    sta lastPipe
    sep #$20
    lda #SFX_FLAP
    tsb sfxMask
    lda #ST_PLAY
    sta state
    jsr DrawScore
@r:
    rts

; ---------------- playing ----------------
PlayUpdate:
    rep #$20
    lda joyPress
    and #START_BTN
    sep #$20
    beq @np
    jmp Pause
@np:
    lda msgTimer        ; "PARABENS" message disappears by itself
    beq @nm
    dec msgTimer
    bne @nm
    jsr ClearMsg
@nm:
    jsr ScrollWorld
    rep #$20
    lda joyPress
    and #FLAP_MASK
    beq @nf
    lda #FLAP
    sta velY
    sep #$20
    lda #SFX_FLAP
    tsb sfxMask
@nf:
    sep #$20
    jsr ApplyGravity
    jsr CheckGround
    bcc @ng
    jsr Die
    jmp EnterGameOver
@ng:
    jsr CheckPipes
    bcc @np2
    jmp Die
@np2:
    jmp CheckScore

Pause:
    ldx #StrPaused
    jsr DrawStr
    stz APUIO2          ; music off while paused
    rep #$20
    stz joyPress
    sep #$20
@l:
    jsr WaitFrame
    rep #$20
    lda joyPress
    stz joyPress
    and #START_BTN
    sep #$20
    beq @l
    rep #$20
    ldx #$007E
@c:
    stz textBuf+$300,x  ; clear rows 12-13
    dex
    dex
    bpl @c
    sep #$20
    lda #$01
    sta textDirty
    lda song
    sta APUIO2
    rts

Die:
    lda #SFX_HIT
    tsb sfxMask
    lda #31
    sta coldata
    lda #ST_DYING
    sta state
    rep #$20
    stz velY
    sep #$20
    rts

; ---------------- dying (falling) ----------------
DyingUpdate:
    jsr ApplyGravity
    jsr CheckGround
    bcc @r
    jsr EnterGameOver
@r:
    rts

; ---------------- game over ----------------
EnterGameOver:
    lda #ST_OVER
    sta state
    stz newBest
    stz msgTimer
    rep #$20
    lda score
    cmp best
    beq @nb
    bcc @nb
    sta best
    sep #$20
    lda #$01
    sta newBest
    jsr SaveDiffBest
@nb:
    sep #$20
    jsr CheckUnlocks
    jsr ClearText
    ldx #StrGameOver
    jsr DrawStr
    jsr DrawPanel
    ldx #StrScore
    jsr DrawStr
    ldx #StrBest
    jsr DrawStr
    rep #$20
    lda score
    sta numVal
    lda #10
    sta txtRow
    sep #$20
    lda #$07            ; big, panel font, palette 1
    sta txtModeV
    jsr DrawNumber
    rep #$20
    lda best
    sta numVal
    lda #14
    sta txtRow
    sep #$20
    lda #$07
    sta txtModeV
    jsr DrawNumber
    lda newBest
    beq @x
    ldx #StrNewBest
    jsr DrawStr
@x:
    lda newUnlock
    beq @y
    ldx #StrNewBird
    jsr DrawStr
@y:
    lda #45
    sta timer
    rts

; birds are earned by the score of a single game: 10, 25, 50, 100
CheckUnlocks:
    stz newUnlock
    stz tmp2
    rep #$20
    lda score
    cmp #10
    bcc @done
    sep #$20
    lda #$02
    tsb tmp2
    rep #$20
    lda score
    cmp #25
    bcc @done
    sep #$20
    lda #$04
    tsb tmp2
    rep #$20
    lda score
    cmp #50
    bcc @done
    sep #$20
    lda #$08
    tsb tmp2
    rep #$20
    lda score
    cmp #100
    bcc @done
    sep #$20
    lda #$10
    tsb tmp2
@done:
    sep #$20
    lda unlocked
    eor #$FF
    and tmp2
    beq @r
    sta newUnlock
    tsb unlocked
    jsr SaveSettings
@r:
    rts

ShowCongrats:
    ldx #StrCongrats
    jsr DrawStr
    rep #$20
    lda score
    sta numVal
    lda #10
    sta txtRow
    sep #$20
    lda #$09            ; big, orange
    sta txtModeV
    jsr DrawNumber
    ldx #StrPontos
    jsr DrawStr
    lda #150
    sta msgTimer
    rts

ClearMsg:
    rep #$20
    ldx #$017E
@c:
    stz textBuf+$1C0,x  ; clear rows 7-12
    dex
    dex
    bpl @c
    sep #$20
    lda #$01
    sta textDirty
    rts

OverUpdate:
    lda timer
    beq @ready
    dec timer
    bne @r
    ldx #StrPressA
    jsr DrawStr
@r:
    rts
@ready:
    rep #$20
    lda joyPress
    and #ANY_BTN
    sep #$20
    beq @r2
    jsr Restart
@r2:
    rts

Restart:
    jsr FadeOut
    jsr ResetPlayfield
    lda musicSel
    bne @keep
    jsr ApplyMusic      ; random mode: new song every game (loads while the screen is black)
@keep:
    jsr EnterReady
    lda #96
    jsr BobBird
    jsr UpdateBirdSprite
    jsr FadeIn
    rts

ResetPlayfield:
    lda #$80            ; forced blank
    sta brightness
    jsr WaitFrame
    stz NMITIMEN
    ldx #$5000
    stx tmp
    ldx #Bg1Map & $FFFF
    ldy #4096
    lda #Bg1Map >> 16
    jsr DmaVram
    rep #$20
    stz scrollX
    lda #33
    sta nextCol
    lda #$FFFF
    sta pipeGap
    sta pipeGap+2
    sta pipeGap+4
    sta pipeGap+6
    stz score
    stz velY
    sep #$20
    stz scrollSub
    stz colPending
    stz coldata
    lda #$81
    sta NMITIMEN
    rts

; ===============================================================
;  World / bird
; ===============================================================
ScrollWorld:
    lda scrollSub
    clc
    adc speedSub
    sta scrollSub
    rep #$20
    lda scrollX
    adc #$0001          ; 1 px + speedSub/256 per frame
    sta scrollX
    sep #$20
    jmp UpdateColumns

UpdateColumns:
    lda colPending
    bne @done
    rep #$20
    lda scrollX
    clc
    adc #264
    lsr a
    lsr a
    lsr a
    sec
    sbc nextCol
    and #$1FFF
    beq @done16
    cmp #$1000
    bcs @done16
    sep #$20
    jmp BuildColumn
@done16:
    sep #$20
@done:
    rts

; build tilemap column 'nextCol' into colBuf (uploaded in NMI)
BuildColumn:
    rep #$20
    lda nextCol
    and #$001F
    sta tmp
    lda nextCol
    and #$0020
    beq @s0
    lda #$0400
@s0:
    clc
    adc tmp
    adc #$5000
    sta colVram
    lda nextCol
    lsr a
    lsr a
    lsr a
    lsr a
    and #$0007
    tax                 ; X = pipe slot
    lda nextCol
    and #$000F
    sta tmp2            ; column inside the 16-column pipe period
    sep #$20
    lda tmp2
    bne @have
    lda state
    cmp #ST_PLAY
    bne @nopipe
    jsr RandGap
    sta pipeGap,x
    bra @have
@nopipe:
    lda #$FF
    sta pipeGap,x
@have:
    lda tmp2
    cmp #$04
    bcs @clear
    lda pipeGap,x
    cmp #$FF
    beq @clear
    rep #$20
    and #$00FF
    sta gapRow
    lda tmp2
    clc
    adc #$0C01          ; body tile 1+col, palette 3
    sta bodyT
    clc
    adc #$0004
    sta capAT
    clc
    adc #$0004
    sta capBT
    ldx #$0000
    ldy #$0000
@row:
    tya
    sec
    sbc gapRow
    bpl @below
    cmp #$FFFE
    bcc @body
    beq @capA
    lda capBT
    bra @store
@capA:
    lda capAT
    bra @store
@below:
    cmp gapLenW
    bcc @empty
    beq @capBV
    cmp gapLen1
    beq @capAV
@body:
    lda bodyT
    bra @store
@empty:
    lda #$0000
    bra @store
@capBV:
    lda capBT
    ora #$8000
    bra @store
@capAV:
    lda capAT
    ora #$8000
@store:
    sta colBuf,x
    inx
    inx
    iny
    cpy #24
    bne @row
    bra @fin
@clear:
    .a8
    rep #$20
    ldx #46
@cl:
    stz colBuf,x
    dex
    dex
    bpl @cl
@fin:
    inc nextCol
    lda nextCol
    and #$1FFF
    sta nextCol
    sep #$20
    lda #$01
    sta colPending
    rts

; returns A = random gap row 3..14
RandGap:
    ldy #$0008
@l:
    jsr AdvanceRng
    dey
    bne @l
    lda rng
    eor rng+1
    and #$0F
    cmp gapRange
    bcc @ok
    sbc gapRange
@ok:
    clc
    adc #$03
    rts

AdvanceRng:
    rep #$20
    lda rng
    lsr a
    bcc @n
    eor #$B400
@n:
    sta rng
    sep #$20
    rts

; A = base Y. Gently bobs the bird up and down.
BobBird:
    sta tmp
    rep #$20
    lda frameCount
    lsr a
    lsr a
    and #$001F
    tax
    sep #$20
    lda SineTab,x
    clc
    adc tmp
    sta birdY+1
    stz birdY
    rep #$20
    stz velY
    sep #$20
    rts

ApplyGravity:
    rep #$20
    lda velY
    clc
    adc #GRAV
    bmi @st
    cmp #MAXV
    bcc @st
    lda #MAXV
@st:
    sta velY
    lda birdY
    clc
    adc velY
    sta birdY
    bit velY
    bpl @ok
    bcs @ok
    stz birdY           ; hit the ceiling
    stz velY
@ok:
    sep #$20
    rts

; carry set = touched the ground
CheckGround:
    lda birdY+1
    cmp #GROUND_Y
    bcc @no
    lda #GROUND_Y
    sta birdY+1
    stz birdY
    sec
    rts
@no:
    clc
    rts

; carry set = hit a pipe
CheckPipes:
    rep #$20
    lda scrollX
    clc
    adc #67             ; bird left edge (world)
    jsr TestEdge
    bcs @hit
    lda scrollX
    clc
    adc #76             ; bird right edge (world)
    jsr TestEdge
    bcs @hit
    sep #$20
    clc
    rts
@hit:
    sep #$20
    sec
    rts

.a16
; A = world x of a bird edge. carry set = collision
TestEdge:
    sta tmp
    and #$007F
    cmp #$0001
    bcc @no
    cmp #$001F
    bcs @no
    lda tmp
    asl a
    xba
    and #$0007
    tax
    lda pipeGap,x
    and #$00FF
    cmp #$00FF
    beq @no
    asl a
    asl a
    asl a
    sta tmp2            ; gap top in pixels
    lda birdY
    xba
    and #$00FF
    clc
    adc #$0003          ; bird hitbox top
    cmp tmp2
    bcc @yes
    clc
    adc #$0009          ; bird hitbox bottom
    sec
    sbc tmp2
    cmp gapPx
    bcs @yes
@no:
    clc
    rts
@yes:
    sec
    rts

; A = index of the last pipe whose right edge passed the bird centre
CurPipeQ:
    lda scrollX
    clc
    adc #40
    lsr a
    lsr a
    lsr a
    lsr a
    lsr a
    lsr a
    lsr a
    rts

.a8
CheckScore:
    rep #$20
    jsr CurPipeQ
    cmp lastPipe
    beq @no
    sta lastPipe
    and #$0007
    tax
    lda pipeGap,x
    and #$00FF
    cmp #$00FF
    beq @no
    lda score
    cmp #9999
    bcs @no
    inc a
    sta score
    sep #$20
    lda #SFX_POINT
    tsb sfxMask
    inc hundredCnt      ; every 100 points: congratulations, without stopping the game
    lda hundredCnt
    cmp #100
    bne @ds
    stz hundredCnt
    jsr DrawScore
    jmp ShowCongrats
@ds:
    jmp DrawScore
@no:
    .a16
    sep #$20
    rts

UpdateFlash:
    lda coldata
    beq @d
    sec
    sbc #$03
    bcs @s
    lda #$00
@s:
    sta coldata
@d:
    rts

UpdateBirdSprite:
    inc wingTimer
    lda state
    cmp #ST_DYING
    bcs @dead
    cmp #ST_PLAY
    bne @lvl
    rep #$20
    lda velY
    bmi @a0
    cmp #$0200
    bcc @a1
    cmp #$0380
    bcc @a2
    cmp #$0500
    bcc @a3
    sep #$20
    bra @dead
@a0:
    sep #$20
    lda #0
    bra @flap
@a1:
    sep #$20
    lda #3
    bra @flap
@a2:
    sep #$20
    lda #6
    bra @flap
@a3:
    sep #$20
    lda #9
    bra @still
@lvl:
    lda #3
    bra @flap
@dead:
    lda #12
    bra @still
@flap:
    sta tmp
    rep #$20
    lda wingTimer
    lsr a
    lsr a
    and #$0003
    tax
    sep #$20
    lda WingSeq,x
    clc
    adc tmp
    bra @set
@still:
    inc a               ; wing in the middle position
@set:
    rep #$20
    and #$00FF
    tax
    sep #$20
    lda BirdTileTab,x
    sta tmp
    rep #$20
    lda skin
    and #$00FF
    tax
    sep #$20
    lda tmp
    clc
    adc SkinTile,x
    sta oamBuf+2
    lda SkinAttr,x
    sta oamBuf+3
    lda birdX
    sta oamBuf
    lda birdY+1
    dec a
    sta oamBuf+1
    rts

; ===============================================================
;  Text (BG3 shadow tilemap)
; ===============================================================
ClearText:
    rep #$20
    ldx #$07FE
@c:
    stz textBuf,x
    dex
    dex
    bpl @c
    sep #$20
    lda #$01
    sta textDirty
    rts

; txtModeV: bit0 = big, bit1 = panel font, bits2-4 = palette
SetMode:
    rep #$20
    lda txtModeV
    and #$001C
    xba
    ora #$2000          ; priority
    sta txtAttr
    lda txtModeV
    and #$0003
    asl a
    tax
    lda BaseTab,x
    sta txtBase
    lda txtModeV
    and #$0001
    sta txtBig
    sep #$20
    rts

; X = string record: col, row, mode, glyphs..., $FF
DrawStr:
    lda.w $0002,x
    sta txtModeV
    phx
    jsr SetMode
    plx
    rep #$20
    lda.w $0001,x
    and #$00FF
    asl a
    asl a
    asl a
    asl a
    asl a
    sta tmp
    lda.w $0000,x
    and #$00FF
    clc
    adc tmp
    asl a
    sta txtPos
    sep #$20
    inx
    inx
    inx
@lp:
    lda.w $0000,x
    cmp #$FF
    beq @end
    phx
    jsr PutGlyph
    plx
    inx
    bra @lp
@end:
    lda #$01
    sta textDirty
    rts

; A = glyph index. Writes at txtPos and advances it.
PutGlyph:
    rep #$20
    and #$00FF
    ldy txtBig
    beq @small
    asl a
    asl a
    clc
    adc txtBase
    ora txtAttr
    ldy txtPos
    sta textBuf,y
    inc a
    sta textBuf+2,y
    inc a
    sta textBuf+64,y
    inc a
    sta textBuf+66,y
    tya
    clc
    adc #$0004
    sta txtPos
    sep #$20
    rts
@small:
    .a16
    clc
    adc txtBase
    ora txtAttr
    ldy txtPos
    sta textBuf,y
    iny
    iny
    sty txtPos
    sep #$20
    rts

; numVal -> digits[0..3], tmp2 = number of significant digits
ToDecimal:
    rep #$20
    lda numVal
    ldy #$0000
@k:
    cmp #1000
    bcc @k2
    sbc #1000
    iny
    bra @k
@k2:
    sty digits
    ldy #$0000
@h:
    cmp #100
    bcc @h2
    sbc #100
    iny
    bra @h
@h2:
    sty digits+2
    ldy #$0000
@t:
    cmp #10
    bcc @t2
    sbc #10
    iny
    bra @t
@t2:
    sty digits+4
    sta digits+6
    lda #$0004
    sta tmp2
    ldx #$0000
@cnt:
    lda digits,x
    bne @done
    dec tmp2
    inx
    inx
    cpx #$0006
    bne @cnt
@done:
    sep #$20
    rts

; draws numVal centred on row txtRow using txtModeV
DrawNumber:
    jsr SetMode
    jsr ToDecimal
    rep #$20
    lda txtBig
    beq @sm
    lda #16
    sec
    sbc tmp2
    bra @c
@sm:
    lda tmp2
    lsr a
    sta tmp
    lda #16
    sec
    sbc tmp
@c:
    sta tmp
    lda txtRow
    asl a
    asl a
    asl a
    asl a
    asl a
    clc
    adc tmp
    asl a
    sta txtPos
    lda #$0004
    sec
    sbc tmp2
    asl a
    tax
@lp:
    lda digits,x
    inc a               ; glyph '0' is index 1
    phx
    sep #$20
    jsr PutGlyph
    plx
    rep #$20
    inx
    inx
    cpx #$0008
    bne @lp
    sep #$20
    lda #$01
    sta textDirty
    rts

DrawScore:
    rep #$20
    ldx #$007E
@c:
    stz textBuf+$C0,x   ; clear rows 3-4
    dex
    dex
    bpl @c
    lda score
    sta numVal
    lda #$0003
    sta txtRow
    sep #$20
    lda #$01
    sta txtModeV
    jmp DrawNumber

; score panel: rows 8-16, cols 8-23
DrawPanel:
    rep #$20
    lda #(8*32+8)*2
    sta txtPos
    lda #473+$2400
    sta tmp
    lda #474+$2400
    sta tmp2
    lda #472+$2400
    jsr PanelRow
    ldy #$0007
@m:
    phy
    lda #476+$2400
    sta tmp
    lda #477+$2400
    sta tmp2
    lda #475+$2400
    jsr PanelRow
    ply
    dey
    bne @m
    lda #479+$2400
    sta tmp
    lda #480+$2400
    sta tmp2
    lda #478+$2400
    jsr PanelRow
    sep #$20
    rts

.a16
; A = left tile, tmp = middle tile, tmp2 = right tile
PanelRow:
    ldx txtPos
    sta textBuf,x
    inx
    inx
    ldy #14
    lda tmp
@l:
    sta textBuf,x
    inx
    inx
    dey
    bne @l
    lda tmp2
    sta textBuf,x
    lda txtPos
    clc
    adc #64
    sta txtPos
    rts
.a8

; ===============================================================
;  NMI (vblank): DMA uploads, scroll, joypad
; ===============================================================
Nmi:
    rep #$30
    pha
    phx
    phy
    phd
    phb
    lda #$0000
    tcd
    sep #$20
    lda #$00
    pha
    plb
    lda RDNMI
    lda nmiReady
    bne @go
    jmp @skip
@go:
    stz OAMADDL
    stz OAMADDH
    stz DMAP0
    lda #$04
    sta BBAD0
    ldx #oamBuf
    stx A1T0L
    stz A1B0
    ldx #544
    stx DAS0L
    lda #$01
    sta MDMAEN

    lda colPending
    beq @nocol
    lda #$81            ; increment by 32 words (vertical column)
    sta VMAIN
    ldx colVram
    stx VMADDL
    lda #$01
    sta DMAP0
    lda #$18
    sta BBAD0
    ldx #colBuf
    stx A1T0L
    stz A1B0
    ldx #48
    stx DAS0L
    lda #$01
    sta MDMAEN
    stz colPending
@nocol:
    lda textDirty
    beq @notext
    lda #$80
    sta VMAIN
    ldx #$5C00
    stx VMADDL
    lda #$01
    sta DMAP0
    lda #$18
    sta BBAD0
    ldx #textBuf
    stx A1T0L
    stz A1B0
    ldx #2048
    stx DAS0L
    lda #$01
    sta MDMAEN
    stz textDirty
@notext:
    lda scrollX
    sta BG1HOFS
    lda scrollX+1
    sta BG1HOFS
    rep #$20
    lda scrollX
    lsr a
    lsr a
    sta nmiTmp
    sep #$20
    lda nmiTmp
    sta BG2HOFS
    lda nmiTmp+1
    sta BG2HOFS
    lda coldata
    ora #$E0
    sta COLDATA
    lda brightness
    sta INIDISP
    stz nmiReady
    lda #$01
    sta frameDone
@skip:
@jw:
    lda HVBJOY
    and #$01
    bne @jw
    rep #$20
    lda joy
    sta joyPrev
    lda JOY1L
    sta joy
    lda joyPrev
    eor #$FFFF
    and joy
    ora joyPress
    sta joyPress
    rep #$30
    plb
    pld
    ply
    plx
    pla
    rti

EmptyHandler:
    rti

; ===============================================================
;  Data (bank 0)
; ===============================================================
ZeroByte:
    .db 0

SineTab:
    .db 0, 1, 2, 2, 3, 3, 4, 4, 4, 4, 4, 3, 3, 2, 2, 1
    .db 0, -1, -2, -2, -3, -3, -4, -4, -4, -4, -4, -3, -3, -2, -2, -1

WingSeq:
    .db 0, 1, 2, 1

BirdTileTab:
    .db 0, 2, 4, 6, 8, 10, 12, 14, 32, 34, 36, 38, 40, 42, 44

BaseTab:
    .dw 0, 64, 244, 292

; string records: col, row, mode (bit0 big, bit1 panel, bits2-3 palette)
SkinTile:
    .db 0, 64, 128, 192, 0      ; first sprite tile of each bird (blood uses the 2nd name table)
SkinAttr:
    .db $30, $32, $34, $36, $39 ; priority 3 + palette (+ name table bit)
SkinBitTab:
    .db $01, $02, $04, $08, $10
MenuRowY:
    .db 92, 108, 124, 140, 156
SpeedTab:
    .db $40, $80, $C0           ; easy 1.25, medium 1.5, hard 1.75 px per frame
GapTab:
    .db 8, 7, 6                 ; gap height in tiles
RangeTab:
    .db 11, 12, 13              ; 19 - gap
DiffBestOff:
    .dw 12, 2, 14               ; SRAM offset of each difficulty's best score
CodeSeq:
    .dw $0800, $0800, $0400, $0400, $0200, $0100, $0200, $0100, $8000, $0080

; string records: col, row, mode (bit0 big, bit1 panel, bits2-3 palette)
StrTitle1:
    .db 10, 3, $09
    .str "FLAPPY"
StrTitle2:
    .db 12, 5, $09
    .str "BIRD"
StrSub:
    .db 10, 8, $0C
    .str "SNES EDITION"
StrGetReady:
    .db 7, 5, $0D
    .str "GET READY"
StrTapToFlap:
    .db 8, 19, $00
    .str "PRESS A TO FLAP"
StrGameOver:
    .db 7, 4, $09
    .str "GAME OVER"
StrScore:
    .db 13, 9, $06
    .str "SCORE"
StrBest:
    .db 14, 13, $06
    .str "BEST"
StrNewBest:
    .db 11, 17, $08
    .str "NEW BEST!"
StrNewBird:
    .db 5, 19, $14
    .str "NOVO PASSARO LIBERADO!"
StrPressA:
    .db 8, 21, $00
    .str "PRESS A TO RETRY"
StrPaused:
    .db 10, 12, $01
    .str "PAUSED"
StrCongrats:
    .db 7, 7, $0D
    .str "PARABENS!"
StrPontos:
    .db 12, 12, $00
    .str "PONTOS!"
StrLoading:
    .db 17, 14, $10
    .str "CARREGANDO  "
StrCredit:
    .db 3, 26, $00
    .str "FEITO POR @FERNANDOKASUIA"

; main menu
LabelTab:
    .dw LbStart, LbMusic, LbDiff, LbBird, LbCheat
LabelSelTab:
    .dw LsStart, LsMusic, LsDiff, LsBird, LsCheat
LbStart:
    .db 3, 12, $10
    .str "INICIAR"
LbMusic:
    .db 3, 14, $10
    .str "MUSICA"
LbDiff:
    .db 3, 16, $10
    .str "DIFICULDADE"
LbBird:
    .db 3, 18, $10
    .str "PASSARO"
LbCheat:
    .db 3, 20, $10
    .str "TRAPACA"
LsStart:
    .db 3, 12, $14
    .str "INICIAR"
LsMusic:
    .db 3, 14, $14
    .str "MUSICA"
LsDiff:
    .db 3, 16, $14
    .str "DIFICULDADE"
LsBird:
    .db 3, 18, $14
    .str "PASSARO"
LsCheat:
    .db 3, 20, $14
    .str "TRAPACA"
ArrowTab:
    .dw ArL1, ArR1, ArL2, ArR2, ArL3, ArR3
ArL1:
    .db 15, 14, $10
    .str "<"
ArR1:
    .db 29, 14, $10
    .str ">"
ArL2:
    .db 15, 16, $10
    .str "<"
ArR2:
    .db 29, 16, $10
    .str ">"
ArL3:
    .db 15, 18, $10
    .str "<"
ArR3:
    .db 29, 18, $10
    .str ">"
; 16-byte value records
DiffNames:
    .db 17, 16, $10
    .str "FACIL       "
    .db 17, 16, $10
    .str "MEDIO       "
    .db 17, 16, $10
    .str "DIFICIL     "
SkinNames:
    .db 17, 18, $10
    .str "CLASSICO    "
    .db 17, 18, $10
    .str "SILVER BIRD "
    .db 17, 18, $10
    .str "SANCTO BIRD "
    .db 17, 18, $10
    .str "METAL BIRD  "
    .db 17, 18, $10
    .str "BLOOD BIRD  "
CheatNames:
    .db 17, 20, $10
    .str "[ ] INATIVA "
    .db 17, 20, $10
    .str "[X] ATIVADA "
HintTab:
    .dw Hint1, Hint2, Hint3, Hint4
Hint1:
    .db 3, 22, $10
    .str "SILVER BIRD COM 10 PONTOS"
Hint2:
    .db 3, 22, $10
    .str "SANCTO BIRD COM 25 PONTOS"
Hint3:
    .db 3, 22, $10
    .str "METAL BIRD COM 50 PONTOS"
Hint4:
    .db 3, 22, $10
    .str "BLOOD BIRD COM 100 PONTOS"
StrHintAll:
    .db 3, 22, $10
    .str "TODOS OS PASSAROS LIBERADOS"
StrHintCheat:
    .db 4, 22, $14
    .str "TRAPACA - TUDO LIBERADO"

; generated by the builder: MUSIC_OPTS, ROM_SIZE_CODE, MusicNames, ApuLists
;@APU_LISTS@

; ---------------- cartridge header ----------------
.org $FFC0
    .db "FLAPPY BIRD SNES     "
    .db $20             ; LoROM, SlowROM
    .db $02             ; ROM + RAM + battery
    .db ROM_SIZE_CODE   ; ROM size
    .db $01             ; 2KB SRAM
    .db $01             ; North America (NTSC)
    .db $00             ; developer
    .db $00             ; version
    .dw $FFFF, $0000    ; checksum complement / checksum (patched by builder)
; native vectors
    .dw $0000, $0000
    .dw EmptyHandler, EmptyHandler, EmptyHandler, Nmi, $0000, EmptyHandler
; emulation vectors
    .dw $0000, $0000
    .dw EmptyHandler, $0000, EmptyHandler, Nmi, Reset, EmptyHandler

; ===============================================================
.bank 1
Palette:
    .blob palette
Bg1Tiles:
    .blob bg1tiles
Bg1Tiles_end:
Bg1Map:
    .blob bg1map
Bg3Tiles:
    .blob bg3tiles
Bg3Tiles_end:
SprTiles:
    .blob sprtiles
SprTiles_end:
Bg2Map:
    .blob bg2map

.bank 2
Bg2Tiles:
    .blob bg2tiles
Bg2Tiles_end:

; audio images (generated by the builder, banks 3+)
;@APU_DATA@
