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
BG1VOFS  = $210E
BG2HOFS  = $210F
BG2VOFS  = $2110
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
JOY2L    = $421A
DMAP0    = $4300
BBAD0    = $4301
A1T0L    = $4302
A1B0     = $4304
DAS0L    = $4305

; ---------------- direct page variables ----------------
frameDone  = $00
nmiReady   = $01
brightness = $02
frameCount = $04   ; word
joy        = $06   ; word
joyPrev    = $08   ; word
joyPress   = $0A   ; word, buttons newly pressed (controller 1)
textDirty  = $1A
coldata    = $1B   ; white flash intensity
rng        = $1C   ; word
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
nmiTmp     = $40   ; word (NMI only)
bodyT      = $42   ; word
capAT      = $44   ; word
capBT      = $46   ; word
gapRow     = $48   ; word
sfxMask    = $58   ; voices to key on this frame
sfxCount   = $59   ; command counter sent to the APU
song       = $5A   ; value last sent on $2142
apuImage   = $5B   ; audio image currently loaded ($FF = none)
apuRunning = $5C   ; our driver is running (can be asked to reload)
apuKick    = $5D
apuLen     = $5E   ; word
apuPtr     = $60   ; 3 bytes
musicSel   = $63   ; music option (see ApplyMusic)
curMusic   = $64   ; music currently playing
selTimer   = $65   ; frames until the title-screen selection is loaded
cursor     = $66   ; main menu item
diff       = $68   ; 0 easy, 1 medium, 2 hard
cheatOn    = $69   ; secret code active (every normal bird unlocked)
cheatSeen  = $6A   ; show the cheat checkbox in the menu
codeIdx    = $6C   ; progress through the secret code
speedSub   = $6F   ; scroll speed (sub-pixels per frame)
gapRange   = $70   ; number of possible gap positions
menuItems  = $71   ; visible menu items (4 or 5)
gapLenW    = $72   ; word, gap height in tiles
gapLen1    = $74   ; word, gap height + 1
gapPx      = $76   ; word, gap height in pixels
menuI      = $79   ; menu drawing loop counter

; ---- player context ($80-$AF). In 2-player mode the block is swapped with the
;      copy of the player being updated (ctxP1 / ctxP2), so the same code runs both.
CTX        = $80
state      = $80
scrollSub  = $81
birdX      = $82
wingTimer  = $83
scrollX    = $84   ; word, world scroll in pixels
nextCol    = $86   ; word, next world column to draw
birdY      = $88   ; word, 8.8 fixed (high byte = pixel)
velY       = $8A   ; word, 8.8 signed
score      = $8C   ; word
lastPipe   = $8E   ; word
pipeGap    = $90   ; 8 bytes, gap row per pipe slot ($FF = no pipe)
timer      = $98
newBest    = $99
msgTimer   = $9A   ; frames left for the "PARABENS" message
hundredCnt = $9B   ; points since the last message
skin       = $9C   ; 0 classic .. 8 ice, 9 omega
lives      = $9D
newUnlock  = $9E   ; a bird was unlocked in the last game
keepScore  = $9F   ; respawning: keep the score
pPress     = $A0   ; word, buttons newly pressed by this player
player     = $A2   ; 0 = player 1, 1 = player 2 ($A3 stays 0)
best       = $A4   ; word
CTX_LEN    = $30

; ---- globals shared with the NMI (indexed by player)
colPend    = $B0   ; 2 bytes: a column is waiting in colBuf
clearReq   = $B2   ; 2 bytes: clear the pipe rows of that player's map
sprDirty   = $B4   ; 2 bytes: upload bird graphics + palette to that sprite slot
sprWant    = $B6   ; 2 bytes: bird to upload
colVramT   = $B8   ; 2 words
hScroll    = $BC   ; 2 words, scroll of each half (2-player mode)
twoP       = $C0   ; 2-player split screen active
omegaOn    = $C1   ; OMEGA BIRD unlocked (secret code only)
omegaIdx   = $C2   ; progress through the OMEGA code
selCur     = $C3   ; SELECT menu cursor
joy2       = $C4   ; word
joy2Prev   = $C6   ; word
joy2Press  = $C8   ; word
ceilY      = $CA   ; word, top of the playfield (pixels)
gravV      = $CC   ; word
flapV      = $CE   ; word
maxVV      = $D0   ; word
txtRowOff  = $D2   ; word, text row offset of the current player's half
unlockedW  = $D4   ; word, birds earned: bit n = bird n
p2Skin     = $D6
gapBase    = $D7   ; first possible gap row
readyY     = $D8   ; bird height on the GET READY screen
origDiff   = $D9
omegaMsg   = $DA   ; show "OMEGA BIRD LIBERADO" on the menu
menuAct    = $DB   ; SELECT menu result
pressAll   = $DC   ; word, presses of both controllers (menus)
numPad     = $DE   ; word
strCol     = $E0   ; word (high byte always 0)

; SRAM ($70:0000): 0-1 "FB", 2-3 best (medium), 4-5 ~best, 6 boot count, 7 music,
;   8 unlocked birds (bits 1-7), 9 bird, 10 difficulty, 11 cheat, 12-13 best easy, 14-15 best hard,
;   16 = $30 (v3 data present, $20 = v2), 17 unlocked birds (bit 0 = bird 8), 18 OMEGA unlocked, 19 player 2 bird

colBuf     = $0300 ; 24 tilemap words per player ($0300 player 1, $0340 player 2)
ctxP1      = $0400 ; saved player contexts
ctxP2      = $0440
hdmaTab    = $0480 ; HDMA tables (2-player split screen)
oamBuf     = $0800 ; 544 bytes OAM shadow
oamHi      = $0A00
textBuf    = $1000 ; 32x32 BG3 tilemap shadow
TEXT_SAVE  = $7F0000 ; copy of textBuf while the SELECT menu is open

; ---------------- constants ----------------
ST_TITLE  = 0
ST_READY  = 1
ST_PLAY   = 2
ST_DYING  = 3
ST_OVER   = 4
ST_RESPAWN = 5
GRAV      = $0038
FLAP      = $FC80
MAXV      = $0600
GRAV2     = $0020      ; 2-player halves are smaller: softer physics
FLAP2     = $FE00
MAXV2     = $0380
CEIL2     = 104        ; world y shown on the first line of each half
GROUND_Y  = 178
SEL_BTN   = $2000
OMEGA     = 9          ; secret bird
NUM_SKINS = 10
MAP1      = $5000      ; BG1 tilemap of player 1 (VRAM word address)
MAP2      = $2000      ; BG1 tilemap of player 2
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

    ldx #MAP2
    stx tmp
    ldx #Bg1Map & $FFFF
    ldy #4096
    lda #Bg1Map >> 16
    jsr DmaVram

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
    stz twoP
    stz player
    jsr SetMode1P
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
    lda skin            ; player 1 bird graphics, uploaded while the screen is off
    ldx #$0000
    jsr LoadSkinNow
    jsr ApplyMusic      ; uploads the sound driver + chosen music

    stz brightness
    lda #$81            ; NMI + auto joypad
    sta NMITIMEN
    jsr FadeIn

MainLoop:
    jsr WaitFrame
    rep #$20
    inc frameCount
    lda joyPress
    ora joy2Press
    sta pressAll
    sep #$20
    lda state
    beq @nosel          ; title screen: SELECT does nothing
    lda twoP
    bne @selok
    lda state
    cmp #ST_DYING       ; let a death finish before opening the menu
    beq @nosel
@selok:
    rep #$20
    lda pressAll
    and #SEL_BTN
    sep #$20
    beq @nosel
    jsr OptionsMenu
    jmp EndFrame
@nosel:
    lda twoP
    bne @two
    rep #$20            ; START on controller 2 adds player 2
    lda joy2Press
    and #START_BTN
    sep #$20
    beq @one
    jsr Start2P
    jmp EndFrame
@one:
    rep #$20
    lda joyPress
    sta pPress
    sep #$20
    jsr Dispatch
    jsr UpdateBirdSprite
    jsr UpdateFlash
    jmp EndFrame
@two:
    rep #$20            ; player 1 (its context is the live one)
    lda joyPress
    sta pPress
    sep #$20
    jsr Dispatch
    jsr UpdateBirdSprite
    lda twoP            ; the menu may have ended 2-player mode
    beq EndFrame
    rep #$20
    lda scrollX
    sta hScroll
    sep #$20
    jsr SwapToP2
    rep #$20
    lda joy2Press
    sta pPress
    sep #$20
    jsr Dispatch
    jsr UpdateBirdSprite
    rep #$20
    lda scrollX
    sta hScroll+2
    sep #$20
    jsr SwapToP1
EndFrame:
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
    stz joy2Press
    sep #$20
    jmp MainLoop

; ---------------- player contexts ----------------
; save player 1's context, load player 2's
SwapToP2:
    ldx #ctxP1
    jsr SaveCtx
    ldx #ctxP2
    jmp LoadCtx

SwapToP1:
    ldx #ctxP2
    jsr SaveCtx
    ldx #ctxP1
    jmp LoadCtx

; X = save area. Copies the live context there.
SaveCtx:
    rep #$20
    ldy #$0000
@l:
    lda.w CTX,y
    sta.w $0000,x
    inx
    inx
    iny
    iny
    cpy #CTX_LEN
    bne @l
    sep #$20
    rts

; X = save area. Makes it the live context.
LoadCtx:
    rep #$20
    ldy #$0000
@l:
    lda.w $0000,x
    sta.w CTX,y
    inx
    inx
    iny
    iny
    cpy #CTX_LEN
    bne @l
    sep #$20
    jmp SetRowOff

; text row offset of the live player's half
SetRowOff:
    rep #$20
    stz txtRowOff
    sep #$20
    lda twoP
    beq @r
    lda player
    beq @r
    lda #14
    sta txtRowOff
@r:
    rts

; physics and layout of the 1-player game
SetMode1P:
    rep #$20
    lda #GRAV
    sta gravV
    lda #FLAP
    sta flapV
    lda #MAXV
    sta maxVV
    stz ceilY
    stz txtRowOff
    sep #$20
    lda #$03
    sta gapBase
    lda #96
    sta readyY
    rts

; physics and layout of each half of the split screen
SetMode2P:
    rep #$20
    lda #GRAV2
    sta gravV
    lda #FLAP2
    sta flapV
    lda #MAXV2
    sta maxVV
    lda #CEIL2
    sta ceilY
    sep #$20
    lda #15
    sta gapBase
    lda #144
    sta readyY
    rts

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
; 5-13 bird themes (need that bird), 14.. user tracks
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
    cmp #FIRST_TRACK
    bcs @track
    dec a               ; options 2-13 -> songs 1-12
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
    sbc #FIRST_TRACK-1  ; image 1..N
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
    cmp #FIRST_TRACK
    bcs @yes
    pha
    sec
    sbc #$04            ; bird 1..9
    jsr SkinAvail
    pla
    rts
@yes:
    sec
    rts

; A = bird. Carry set if it can be played. A is kept.
; OMEGA BIRD only counts when its own code was entered (never through the cheat).
SkinAvail:
    sta tmp
    cmp #$00
    beq @yes
    cmp #OMEGA
    bne @normal
    lda omegaOn
    bne @yes
    bra @no
@normal:
    bcs @no             ; out of range
    lda cheatOn
    bne @yes
    rep #$20
    lda tmp
    and #$00FF
    asl a
    tax
    lda SkinBitTab,x
    and unlockedW
    sep #$20
    beq @no
@yes:
    lda tmp
    sec
    rts
@no:
    lda tmp
    clc
    rts

; A = bird, adds tmp2 (+1/-1) until an available bird is found
NextSkin:
@l:
    clc
    adc tmp2
    bpl @s1
    lda #NUM_SKINS-1
@s1:
    cmp #NUM_SKINS
    bcc @s2
    lda #$00
@s2:
    jsr SkinAvail
    bcc @l
    rts

; ---------------- settings in SRAM ----------------
LoadSettings:
    lda $700010
    cmp #$30
    beq @have
    cmp #$20
    beq @v2
    lda #$00            ; first boot: defaults
    sta $700008
    sta $700009
    sta $70000B
    sta $70000C
    sta $70000D
    sta $70000E
    sta $70000F
    lda #$01
    sta $70000A
@v2:
    lda #$00            ; data from version 2: keep it, add the new fields
    sta $700011
    sta $700012
    sta $700013
    lda #$30
    sta $700010
@have:
    lda $700007
    cmp #MUSIC_OPTS
    bcc @m
    lda #$00
@m:
    sta musicSel
    lda $700008
    and #$FE
    sta unlockedW
    lda $700011
    and #$01
    sta unlockedW+1
    lda $700012
    and #$01
    sta omegaOn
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
    cmp #NUM_SKINS
    bcs @s0
    jsr SkinAvail
    bcs @s
@s0:
    lda #$00
@s:
    sta skin
    lda $700013
    cmp #NUM_SKINS
    bcs @p0
    jsr SkinAvail
    bcs @p
@p0:
    lda #$00
@p:
    sta p2Skin
    lda musicSel
    jsr MusicAvail
    bcs @mo
    stz musicSel
@mo:
    jmp SetDifficulty

SaveSettings:
    lda musicSel
    sta $700007
    lda unlockedW
    sta $700008
    lda unlockedW+1
    sta $700011
    lda omegaOn
    sta $700012
    lda diff
    sta $70000A
    lda cheatOn
    sta $70000B
    lda p2Skin
    sta $700013
    lda twoP            ; in 2-player mode the live context may be player 2
    beq @own
    lda player
    bne @r
@own:
    lda skin
    sta $700009
@r:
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
    lda twoP
    beq @one
    inx                 ; 2-player tables follow the 1-player ones
    inx
    inx
@one:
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
    lda omegaMsg
    beq @h0
    ldx #StrOmegaMsg
    jmp DrawStr
@h0:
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
    cmp #OMEGA          ; the secret bird is never hinted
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
    jsr SkinRec
    jmp DrawStr

; A = index, X = table of 16-byte records -> X = record
SkinRec:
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
    rts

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
    lda #$0A            ; sprites 0-1 (the birds) are 16x16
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
    .dw TitleUpdate, ReadyUpdate, PlayUpdate, DyingUpdate, OverUpdate, RespawnUpdate

; ---------------- title ----------------
TitleUpdate:
    jsr AdvanceRng
    jsr ScrollWorld
    jsr MenuBird
    jsr CheckOmega
    bcc @no
    rts
@no:
    jsr CheckCode
    bcc @nc
    rts
@nc:
    rep #$20
    lda joyPress
    and #$0F00          ; any direction hides the OMEGA message
    sep #$20
    beq @nm
    stz omegaMsg
@nm:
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
    jsr NextSkin
    sta skin
    jsr SkinChanged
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
    jsr SkinChanged
@c1:
    lda p2Skin
    jsr SkinAvail
    bcs @c2
    stz p2Skin
@c2:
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

; OMEGA BIRD code on the main menu: LEFT LEFT Y Y (separate from the cheat code)
CheckOmega:
    rep #$20
    lda joyPress
    beq @none
    pha
    lda omegaIdx
    and #$00FF
    asl a
    tax
    pla
    cmp OmegaSeq,x
    beq @match
    sep #$20
    stz omegaIdx
    rep #$20
    cmp OmegaSeq
    bne @none
    sep #$20
    lda #$01
    sta omegaIdx
    clc
    rts
@match:
    sep #$20
    inc omegaIdx
    lda omegaIdx
    cmp #$04
    bne @no
    stz omegaIdx
    lda #$01
    sta omegaOn
    sta omegaMsg
    lda #OMEGA          ; the secret bird is selected right away
    sta skin
    jsr SkinChanged
    lda #SFX_POINT|SFX_HIT
    tsb sfxMask
    jsr SaveSettings
    lda musicSel
    cmp #$01
    bne @dm
    lda #40
    sta selTimer
@dm:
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
    jsr InitLives
    stz keepScore
    jmp EnterReady

; OMEGA BIRD is the only bird with three lives
InitLives:
    lda #$01
    sta lives
    lda skin
    cmp #OMEGA
    bne @r
    lda #$03
    sta lives
@r:
    rts

EnterReady:
    jsr ClearText
    lda twoP
    bne @two
    ldx #StrGetReady
    jsr DrawStr
    ldx #StrTapToFlap
    jsr DrawStr
    bra @c
@two:
    ldx #Str2Ready
    jsr DrawStr
    ldx #Str2Tap
    jsr DrawStr
    jsr DrawPick
@c:
    lda keepScore
    beq @nk
    jsr DrawScore       ; respawn: the score stays on screen
@nk:
    lda #64
    sta birdX
    lda #ST_READY
    sta state
    rts

; 2 players: "< BIRD NAME >" under GET READY, changed with left/right
DrawPick:
    lda keepScore
    bne @r
    ldx #Str2Pick
    jsr DrawStr
    lda skin
    ldx #SkinNames
    jsr SkinRec
    lda #14
    ldy #8
    jmp DrawStrAt
@r:
    rts

; ---------------- get ready ----------------
ReadyUpdate:
    jsr AdvanceRng
    jsr ScrollWorld
    lda readyY
    jsr BobBird
    lda twoP
    beq @flap
    lda keepScore
    bne @flap
    rep #$20            ; 2 players: each one picks a bird here
    lda pPress
    and #$0300
    sep #$20
    beq @flap
    lda #$01
    sta tmp2
    rep #$20
    lda pPress
    and #$0200
    sep #$20
    beq @rt
    lda #$FF
    sta tmp2
@rt:
    lda skin
    jsr NextSkin
    sta skin
    jsr SkinChanged
    jsr InitLives
    lda player
    beq @p1
    lda skin
    sta p2Skin
@p1:
    jsr SaveSettings
    jsr DrawPick
@flap:
    rep #$20
    lda pPress
    and #FLAP_MASK
    sep #$20
    beq @r
    jsr ClearText
    stz msgTimer
    lda keepScore
    bne @ks
    stz hundredCnt
    rep #$20
    stz score
    sep #$20
@ks:
    stz keepScore
    rep #$20
    lda flapV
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
    lda pPress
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
    lda pPress
    and #FLAP_MASK
    beq @nf
    lda flapV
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

; pauses the whole game (both players); either controller resumes
Pause:
    ldx #StrPaused
    jsr DrawStr0
    stz APUIO2          ; music off while paused
    rep #$20
    stz joyPress
    stz joy2Press
    sep #$20
@l:
    jsr WaitFrame
    rep #$20
    lda joyPress
    ora joy2Press
    stz joyPress
    stz joy2Press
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
    lda twoP            ; no full-screen flash on a split screen
    bne @nf
    lda #31
    sta coldata
@nf:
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
    lda lives
    cmp #$02
    bcc @over
    dec lives           ; OMEGA BIRD: lose a life and come back
    jmp EnterRespawn
@over:
    lda #ST_OVER
    sta state
    stz newBest
    stz msgTimer
    jsr LoadDiffBest    ; the other player may have changed it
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
    lda twoP
    beq @one
    jmp GameOver2
@one:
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

; compact game over for one half of the split screen
GameOver2:
    ldx #Str2GameOver
    jsr DrawStr
    ldx #Str2Score
    jsr DrawStr
    rep #$20
    lda score
    sta numVal
    sep #$20
    lda #12
    ldy #5
    jsr DrawNumAt
    ldx #Str2Best
    jsr DrawStr
    rep #$20
    lda best
    sta numVal
    sep #$20
    lda #24
    ldy #5
    jsr DrawNumAt
    lda newBest
    beq @x
    ldx #Str2NewBest
    jsr DrawStr
@x:
    lda newUnlock
    beq @y
    ldx #Str2NewBird
    jsr DrawStr
@y:
    lda #45
    sta timer
    jmp DrawLabel

; lost one of OMEGA BIRD's lives
EnterRespawn:
    lda #ST_RESPAWN
    sta state
    stz msgTimer
    jsr ClearMsg
    lda twoP
    bne @two
    ldx #StrLifeLost
    jsr DrawStr
    ldx #StrLivesLeft
    jsr DrawStr
    lda lives
    inc a               ; glyph '0' is index 1
    ldx #(14*32+23)*2
    jsr PutGlyphAt
    bra @c
@two:
    ldx #Str2LifeLost
    jsr DrawStr
    ldx #Str2LivesLeft
    jsr DrawStr
    lda lives
    inc a
    ldx #(7*32+23)*2
    jsr PutGlyphAt
@c:
    jsr DrawLives
    lda #80
    sta timer
    rts

RespawnUpdate:
    lda timer
    beq @go
    dec timer
    rts
@go:
    lda #$01
    sta keepScore
    lda twoP
    bne @two
    jsr FadeOut
    jsr ResetPlayfield
    jsr EnterReady
    lda readyY
    jsr BobBird
    jsr UpdateBirdSprite
    jmp FadeIn
@two:
    jsr SoftReset
    jmp EnterReady

; birds are earned by the score of a single game (ScoreNeed table)
CheckUnlocks:
    stz newUnlock
    rep #$20
    stz tmp2
    ldx #$0002          ; bird 1
@l:
    lda score
    cmp ScoreNeed-2,x
    bcc @done
    lda SkinBitTab,x
    tsb tmp2
    inx
    inx
    cpx #OMEGA*2
    bne @l
@done:
    lda unlockedW
    eor #$FFFF
    and tmp2
    beq @r
    tsb unlockedW
    sep #$20
    lda #$01
    sta newUnlock
    jsr SaveSettings
@r:
    sep #$20
    rts

ShowCongrats:
    lda twoP
    beq @one
    ldx #Str2Congrats
    jsr DrawStr
    lda #150
    sta msgTimer
    rts
@one:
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
    lda twoP
    beq @one
    lda #4              ; rows 4-7 of this player's half
    ldy #4
    jmp ClearRows
@one:
    lda #7              ; rows 7-14
    ldy #8
    jmp ClearRows

OverUpdate:
    lda timer
    beq @ready
    dec timer
    bne @r
    lda twoP
    bne @t2
    ldx #StrPressA
    jmp DrawStr
@t2:
    ldx #Str2PressA
    jmp DrawStr
@r:
    rts
@ready:
    rep #$20
    lda pPress
    and #ANY_BTN
    sep #$20
    beq @r2
    stz keepScore
    jsr InitLives
    lda twoP
    bne @two
    jmp Restart
@two:
    jsr SoftReset
    jmp EnterReady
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
    lda readyY
    jsr BobBird
    jsr UpdateBirdSprite
    jsr FadeIn
    rts

; 1 player: reload the whole BG1 map with the screen off
ResetPlayfield:
    lda #$80            ; forced blank
    sta brightness
    jsr WaitFrame
    stz NMITIMEN
    ldx #MAP1
    stx tmp
    ldx #Bg1Map & $FFFF
    ldy #4096
    lda #Bg1Map >> 16
    jsr DmaVram
    lda twoP
    beq @one
    ldx #MAP2
    stx tmp
    ldx #Bg1Map & $FFFF
    ldy #4096
    lda #Bg1Map >> 16
    jsr DmaVram
@one:
    jsr ResetWorld
    stz colPend
    stz colPend+1
    stz clearReq
    stz clearReq+1
    stz coldata
    lda #$81
    sta NMITIMEN
    rts

; scroll, columns and pipes of the live player back to the start
ResetWorld:
    rep #$20
    stz scrollX
    lda #33
    sta nextCol
    lda #$FFFF
    sta pipeGap
    sta pipeGap+2
    sta pipeGap+4
    sta pipeGap+6
    stz velY
    sep #$20
    stz scrollSub
    rts

; 2 players: restart one half while the other keeps playing. The NMI wipes the
; pipe rows of this player's map, so nothing is reloaded with the screen off.
SoftReset:
    jsr ResetWorld
    rep #$20
    lda player
    and #$00FF
    tax
    sep #$20
    stz colPend,x
    lda #$01
    sta clearReq,x
    rep #$20
    txa
    asl a
    tax
    stz hScroll,x
    sep #$20
    rts

; ---------------- 2-player mode ----------------
; START on controller 2: both players start over on a split screen
Start2P:
    lda selTimer
    beq @go
    stz selTimer
    jsr PreviewMusic
@go:
    jsr FadeOut
    lda #$01
    sta twoP
    jsr SetMode2P
    jsr SetDifficulty
    jsr SaveSettings
    stz player
    jsr ResetPlayfield
    jsr LoadDiffBest
    jsr InitLives
    stz keepScore
    stz msgTimer
    rep #$20
    stz score
    stz hScroll
    stz hScroll+2
    sep #$20
    jsr ClearAllText
    jsr SetRowOff
    jsr EnterReady
    lda readyY
    jsr BobBird
    jsr UpdateBirdSprite
    ldx #ctxP2          ; player 2 starts as a copy of player 1 ...
    jsr SaveCtx
    jsr SwapToP2        ; (saves player 1 too)
    lda #$01            ; ... with its own number and bird
    sta player
    jsr SetRowOff
    lda p2Skin
    jsr SkinAvail
    bcs @sk
    lda #$00
@sk:
    sta skin
    cmp ctxP1+skin-CTX  ; same bird as player 1? offer the next one
    bne @diff
    lda #$01
    sta tmp2
    lda skin
    jsr NextSkin
    sta skin
@diff:
    lda skin
    sta p2Skin
    jsr SkinChanged
    jsr InitLives
    jsr EnterReady
    jsr UpdateBirdSprite
    jsr SwapToP1
    jsr SaveSettings
    jsr FadeIn
    rts

; leaves 2-player mode (back to the title screen)
End2P:
    stz twoP
    stz player
    jsr SetMode1P
    jsr SetDifficulty
    lda #$F0            ; hide player 2's bird
    sta oamBuf+5
    rts

; back to the main menu, from the SELECT menu
GoTitle:
    jsr FadeOut
    lda twoP
    beq @one
    jsr End2P
@one:
    jsr ResetPlayfield
    stz keepScore
    stz msgTimer
    lda #ST_TITLE
    sta state
    stz cursor
    stz omegaMsg
    lda skin
    jsr SkinChanged
    jsr ClearAllText
    jsr DrawMenu
    jsr MenuBird
    jsr UpdateBirdSprite
    jsr FadeIn
    rts

; restart the current match (SELECT menu "RESETAR" or a new difficulty)
ResetMatch:
    lda twoP
    beq @one
    jsr SwapToP2        ; player 2 keeps its bird
    lda skin
    sta p2Skin
    jsr SwapToP1
    jmp Start2P
@one:
    jsr SetDifficulty
    jsr LoadDiffBest
    jsr InitLives
    stz keepScore
    stz msgTimer
    jmp Restart

; ---------------- SELECT: options menu ----------------
; RESETAR / DIFICULDADE / MENU PRINCIPAL. The game is frozen while it is open.
OptionsMenu:
    rep #$20            ; the SELECT press that opened the menu is used up
    stz joyPress
    stz joy2Press
    sep #$20
    jsr SaveText
    stz selCur
    stz menuAct
    lda diff
    sta origDiff
    jsr DrawOptions
@l:
    jsr WaitFrame
    rep #$20
    lda joyPress
    ora joy2Press
    sta pressAll
    stz joyPress
    stz joy2Press
    and #$0800          ; up
    sep #$20
    beq @nu
    lda selCur
    bne @u1
    lda #$03
@u1:
    dec a
    sta selCur
    jsr DrawOptions
@nu:
    rep #$20
    lda pressAll
    and #$0400          ; down
    sep #$20
    beq @nd
    lda selCur
    inc a
    cmp #$03
    bcc @d1
    lda #$00
@d1:
    sta selCur
    jsr DrawOptions
@nd:
    lda selCur
    cmp #$01
    bne @nlr
    rep #$20
    lda pressAll
    and #$0100          ; right
    sep #$20
    beq @nr
    lda #$01
    jsr OptDiff
@nr:
    rep #$20
    lda pressAll
    and #$0200          ; left
    sep #$20
    beq @nlr
    lda #$FF
    jsr OptDiff
@nlr:
    rep #$20
    lda pressAll
    and #$1080          ; A or START: choose
    sep #$20
    beq @na
    lda selCur
    bne @a1
    lda #$01            ; reset
    sta menuAct
    bra @close
@a1:
    cmp #$01
    bne @a2
    lda #$01
    jsr OptDiff
    bra @na
@a2:
    lda #$02            ; main menu
    sta menuAct
    bra @close
@na:
    rep #$20
    lda pressAll
    and #SEL_BTN|$8000  ; SELECT or B: close
    sep #$20
    bne @close
    jmp @l
@close:
    jsr RestoreText
    rep #$20
    stz joyPress
    stz joy2Press
    sep #$20
    lda menuAct
    cmp #$02
    bne @nm
    jmp GoTitle
@nm:
    cmp #$01
    beq @reset
    lda diff            ; a new difficulty needs a fresh match
    cmp origDiff
    beq @r
@reset:
    jmp ResetMatch
@r:
    rts

; A = +1 / -1
OptDiff:
    clc
    adc diff
    bpl @d1
    lda #$02
@d1:
    cmp #$03
    bcc @d2
    lda #$00
@d2:
    sta diff
    jsr SaveSettings
    jmp DrawOptions

DrawOptions:
    rep #$20            ; panel rows 7-18, cols 6-25
    lda #(7*32+6)*2
    sta txtPos
    lda #18
    sta numPad
    lda #10
    jsr PanelBox
    sep #$20
    ldx #StrOptTitle
    jsr DrawStr0
    ldx #StrOptReset
    jsr DrawStr0
    ldx #StrOptDiff
    jsr DrawStr0
    ldx #StrOptMenu
    jsr DrawStr0
    ldx #StrOptHint
    jsr DrawStr0
    lda diff
    asl a
    asl a
    asl a
    asl a
    rep #$20
    and #$00FF
    clc
    adc #OptDiffNames
    tax
    sep #$20
    jsr DrawStr0
    lda selCur          ; arrow in front of the chosen line
    asl a
    rep #$20
    and #$00FF
    tax
    lda OptRowPos,x
    tax
    sep #$20
    lda #42             ; '>' in the panel font
    jmp PutPanelGlyph

; copies of the BG3 text while the menu covers it
SaveText:
    rep #$20
    ldx #$07FE
@l:
    lda textBuf,x
    sta TEXT_SAVE,x
    dex
    dex
    bpl @l
    sep #$20
    rts

RestoreText:
    rep #$20
    ldx #$07FE
@l:
    lda TEXT_SAVE,x
    sta textBuf,x
    dex
    dex
    bpl @l
    sep #$20
    lda #$01
    sta textDirty
    rts

; ===============================================================
;  World / bird (everything here works on the live player context)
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

; X = player (16-bit index)
PlayerX:
    rep #$20
    lda player
    and #$00FF
    tax
    sep #$20
    rts

UpdateColumns:
    jsr PlayerX
    lda colPend,x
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

; build tilemap column 'nextCol' into this player's colBuf (uploaded in NMI)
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
    pha
    lda player
    and #$00FF
    asl a
    tax
    pla
    clc
    adc MapBaseTab,x
    sta colVramT,x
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
    rep #$20            ; X = this player's colBuf offset
    lda player
    and #$00FF
    xba
    lsr a
    lsr a
    tax                 ; player * $40
    sep #$20
    lda tmp2
    cmp #$04
    bcs @clear
    phx
    rep #$20
    lda nextCol
    lsr a
    lsr a
    lsr a
    lsr a
    and #$0007
    tax
    sep #$20
    lda pipeGap,x
    plx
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
    ldy #24
@cl:
    stz colBuf,x
    inx
    inx
    dey
    bne @cl
@fin:
    inc nextCol
    lda nextCol
    and #$1FFF
    sta nextCol
    sep #$20
    jsr PlayerX
    lda #$01
    sta colPend,x
    rts

; returns A = random gap row (gapBase .. gapBase+gapRange-1)
RandGap:
    ldy #$0008
@l:
    jsr AdvanceRng
    dey
    bne @l
    lda rng
    eor rng+1
    and #$0F
@m:
    cmp gapRange
    bcc @ok
    sbc gapRange
    bra @m
@ok:
    clc
    adc gapBase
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
    adc gravV
    bmi @st
    cmp maxVV
    bcc @st
    lda maxVV
@st:
    sta velY
    lda birdY
    clc
    adc velY
    sta birdY
    bit velY
    bpl @ok
    bcc @clamp          ; wrapped above the top of the world
    xba
    and #$00FF
    cmp ceilY
    bcs @ok
@clamp:
    lda ceilY           ; hit the ceiling
    xba
    sta birdY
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
    lda player
    and #$00FF
    asl a
    asl a
    tay                 ; Y = OAM offset of this player's bird
    sep #$20
    lda BirdTileTab,x
    sta tmp
    lda player
    beq @t1
    lda tmp
    clc
    adc #64             ; player 2's bird graphics are in the second slot
    sta tmp
@t1:
    lda tmp
    sta oamBuf+2,y
    lda player
    asl a
    ora #$30            ; priority 3, palette = player
    sta oamBuf+3,y
    lda birdX
    sta oamBuf,y
    stz tmp
    lda twoP
    beq @y
    lda #256-CEIL2      ; split screen: world y -> line of this player's half
    sta tmp
    lda player
    beq @y
    lda #112-CEIL2
    sta tmp
@y:
    lda birdY+1
    dec a
    clc
    adc tmp
    sta oamBuf+1,y
    rts

; ---------------- bird graphics (sprite slots) ----------------
; the live player's bird changed: upload it to its sprite slot in the next vblank
SkinChanged:
    jsr PlayerX
    lda skin
    sta sprWant,x
    lda #$01
    sta sprDirty,x
    rts

; A = bird, X = slot: upload now (screen must be off)
LoadSkinNow:
    sta sprWant,x
    stz sprDirty,x
    jmp UploadSkin

; X = slot (0/1). Tiles to VRAM $6000 + slot*$400, palette to sprite palette 'slot'.
UploadSkin:
    phx
    lda sprWant,x
    rep #$20
    and #$00FF
    xba
    asl a
    asl a
    asl a               ; bird * 2048
    clc
    adc #SprTiles & $FFFF
    sta A1T0L
    txa
    xba
    asl a
    asl a               ; slot * $400
    clc
    adc #$6000
    sta VMADDL
    lda #2048
    sta DAS0L
    sep #$20
    lda #SprTiles >> 16
    sta A1B0
    lda #$80
    sta VMAIN
    lda #$01
    sta DMAP0
    lda #$18
    sta BBAD0
    lda #$01
    sta MDMAEN
    plx
    txa
    asl a
    asl a
    asl a
    asl a
    ora #$80            ; CGRAM 128 + slot*16
    sta CGADD
    lda sprWant,x
    rep #$20
    and #$00FF
    asl a
    asl a
    asl a
    asl a
    asl a               ; bird * 32
    clc
    adc #SkinPal & $FFFF
    sta A1T0L
    lda #32
    sta DAS0L
    sep #$20
    lda #SkinPal >> 16
    sta A1B0
    stz DMAP0
    lda #$22
    sta BBAD0
    lda #$01
    sta MDMAEN
    rts

; ===============================================================
;  Text (BG3 shadow tilemap). In 2-player mode rows are relative to the
;  live player's half (txtRowOff = 0 or 14).
; ===============================================================
ClearText:
    lda twoP
    bne @half
    jmp ClearAllText
@half:
    lda #0
    ldy #14
    jmp ClearRows

ClearAllText:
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

; A = first row (relative), Y = number of rows
ClearRows:
    rep #$20
    and #$00FF
    clc
    adc txtRowOff
    xba
    lsr a
    lsr a               ; row * 64
    tax
    tya
    xba
    lsr a
    lsr a
    lsr a               ; rows * 32 words
    tay
@c:
    stz textBuf,x
    inx
    inx
    dey
    bne @c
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
    lda.w $0001,x
    sta tmp
    lda.w $0000,x
    bra DrawStrCR

; same, ignoring the 2-player row offset (overlays for the whole screen)
DrawStr0:
    rep #$20
    lda txtRowOff
    pha
    stz txtRowOff
    sep #$20
    jsr DrawStr
    rep #$20
    pla
    sta txtRowOff
    sep #$20
    rts

; A = col, Y = row (relative), X = record (its mode and glyphs, not its position)
DrawStrAt:
    sty tmp
DrawStrCR:              ; A = col, tmp = row
    sta strCol
    lda.w $0002,x
    sta txtModeV
    phx
    jsr SetMode
    plx
    rep #$20
    lda tmp
    and #$00FF
    clc
    adc txtRowOff
    asl a
    asl a
    asl a
    asl a
    asl a
    clc
    adc strCol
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

; A = glyph, X = text position (relative row) in the mode of the last string
PutGlyphAt:
    pha
    rep #$20
    lda txtRowOff
    xba
    lsr a
    lsr a
    stx txtPos
    clc
    adc txtPos
    sta txtPos
    sep #$20
    pla
    jmp PutGlyph

; A = glyph, X = text position (absolute): one small panel-font glyph
PutPanelGlyph:
    rep #$20
    and #$00FF
    clc
    adc #244+$2400
    sta textBuf,x
    sep #$20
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

; draws numVal centred on row txtRow (relative) using txtModeV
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
    clc
    adc txtRowOff
    asl a
    asl a
    asl a
    asl a
    asl a
    clc
    adc tmp
    asl a
    sta txtPos
DrawDigits:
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

; A = col, Y = row (relative): numVal in small white digits, left aligned
DrawNumAt:
    sta strCol
    sty tmp
    lda #$00
    sta txtModeV
    jsr SetMode
    jsr ToDecimal
    rep #$20
    lda tmp
    and #$00FF
    clc
    adc txtRowOff
    asl a
    asl a
    asl a
    asl a
    asl a
    clc
    adc strCol
    asl a
    sta txtPos
    jmp DrawDigits

.a8
DrawScore:
    lda twoP
    bne @two
    lda #3              ; rows 3-4
    ldy #2
    jsr ClearRows
    rep #$20
    lda #$0003
    bra @n
@two:
    .a8
    lda #1              ; rows 1-2 of this half
    ldy #2
    jsr ClearRows
    rep #$20
    lda #$0001
@n:
    sta txtRow
    lda score
    sta numVal
    sep #$20
    lda #$01
    sta txtModeV
    jsr DrawNumber
    jmp DrawLabel

; "P1"/"P2" in the corner of each half, and OMEGA BIRD's lives
DrawLabel:
    lda twoP
    beq DrawLives
    ldx #StrP1
    lda player
    beq @l
    ldx #StrP2
@l:
    jsr DrawStr
DrawLives:
    lda skin
    cmp #OMEGA
    bne @r
    lda twoP
    bne @two
    ldx #StrLives
    jsr DrawStr
    lda lives
    inc a
    ldx #(1*32+7)*2
    jmp PutGlyphAt
@two:
    ldx #Str2Lives
    jsr DrawStr
    lda lives
    inc a
    ldx #(2*32+7)*2
    jmp PutGlyphAt
@r:
    rts

; score panel: rows 8-16, cols 8-23
DrawPanel:
    rep #$20
    lda #(8*32+8)*2
    sta txtPos
    lda #14
    sta numPad
    lda #7
    jsr PanelBox
    sep #$20
    rts

.a16
; txtPos = top-left corner, numPad = inner width, A = inner rows
PanelBox:
    pha
    lda #473+$2400
    sta tmp
    lda #474+$2400
    sta tmp2
    lda #472+$2400
    jsr PanelRow
    ply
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
    lda #$01
    sta textDirty
    rep #$20
    rts

; A = left tile, tmp = middle tile, tmp2 = right tile
PanelRow:
    ldx txtPos
    sta textBuf,x
    inx
    inx
    ldy numPad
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
;  NMI (vblank): DMA uploads, scroll, joypads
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

    ldx #$0000          ; pipe-row wipes first (2-player restarts) ...
    jsr NmiClear
    ldx #$0001
    jsr NmiClear
    ldx #$0000          ; ... then the new columns
    jsr NmiColumn
    ldx #$0001
    jsr NmiColumn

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
    bra @nospr          ; one big upload per frame
@notext:
    ldx #$0000          ; bird graphics, one slot per frame
    lda sprDirty
    bne @spr
    inx
    lda sprDirty+1
    beq @nospr
@spr:
    stz sprDirty,x
    jsr UploadSkin
@nospr:
    lda twoP
    beq @one
    jsr NmiSplit
    bra @scrolled
@one:
    stz HDMAEN
    lda #$51            ; BG1 map $5000, 64x32
    sta BG1SC
    stz BG1VOFS
    stz BG1VOFS
    stz BG2VOFS
    stz BG2VOFS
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
@scrolled:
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
    lda joy2
    sta joy2Prev
    lda JOY2L
    sta joy2
    lda joy2Prev
    eor #$FFFF
    and joy2
    ora joy2Press
    sta joy2Press
    rep #$30
    plb
    pld
    ply
    plx
    pla
    rti

.a8
.i16
; X = player: upload its pending column
NmiColumn:
    lda colPend,x
    beq @r
    stz colPend,x
    lda #$81            ; increment by 32 words (vertical column)
    sta VMAIN
    rep #$20
    txa
    xba
    lsr a
    lsr a
    clc
    adc #colBuf
    sta A1T0L
    txa
    asl a
    tax
    lda colVramT,x
    sta VMADDL
    lda #48
    sta DAS0L
    sep #$20
    stz A1B0
    lda #$01
    sta DMAP0
    lda #$18
    sta BBAD0
    lda #$01
    sta MDMAEN
@r:
    rts

; X = player: wipe rows 13-23 (the visible pipe rows of a half) of its map
NmiClear:
    lda clearReq,x
    beq @r
    stz clearReq,x
    lda #$80
    sta VMAIN
    rep #$20
    lda #MAP1+13*32
    cpx #$0000
    beq @a
    lda #MAP2+13*32
@a:
    sta nmiTmp
    jsr @half
    lda nmiTmp
    clc
    adc #$0400          ; right 32x32 screen
    sta nmiTmp
    jsr @half
    sep #$20
@r:
    rts
@half:
    .a16
    lda nmiTmp
    sta VMADDL
    lda #ZeroByte
    sta A1T0L
    lda #11*32*2
    sta DAS0L
    sep #$20
    stz A1B0
    lda #$09            ; fixed source, two registers
    sta DMAP0
    lda #$18
    sta BBAD0
    lda #$01
    sta MDMAEN
    rep #$20
    rts
.a8

; 2 players: HDMA switches BG1/BG2 map and scroll at line 112
NmiSplit:
    rep #$20
    lda hScroll
    sta hdmaTab+1       ; BG1HOFS: player 1, then player 2
    lda hScroll+2
    sta hdmaTab+4
    lda hScroll
    lsr a
    lsr a
    sta hdmaTab+15      ; BG2HOFS (parallax)
    lda hScroll+2
    lsr a
    lsr a
    sta hdmaTab+18
    lda #CEIL2          ; BG1VOFS / BG2VOFS: both halves show world rows 13-26
    sta hdmaTab+8
    sta hdmaTab+22
    lda #CEIL2-112
    and #$03FF
    sta hdmaTab+11
    sta hdmaTab+25
    sep #$20
    lda #112
    sta hdmaTab
    sta hdmaTab+7
    sta hdmaTab+14
    sta hdmaTab+21
    sta hdmaTab+28
    lda #$01
    sta hdmaTab+3
    sta hdmaTab+10
    sta hdmaTab+17
    sta hdmaTab+24
    sta hdmaTab+30
    stz hdmaTab+6
    stz hdmaTab+13
    stz hdmaTab+20
    stz hdmaTab+27
    stz hdmaTab+32
    lda #$51            ; BG1SC: map 1, then map 2
    sta hdmaTab+29
    lda #(MAP2>>8)|$01
    sta hdmaTab+31
    ldx #$0000          ; channels 1-5
@ch:
    rep #$20
    txa
    asl a
    asl a
    asl a
    asl a
    tay                 ; channel register offset - $10
    sep #$20
    lda HdmaReg,x
    sta $4311,y
    lda HdmaMode,x
    sta $4310,y
    rep #$20
    lda HdmaSrc,x
    and #$00FF
    clc
    adc #hdmaTab
    sta $4312,y
    sep #$20
    lda #$00
    sta $4314,y
    inx
    cpx #$0005
    bne @ch
    lda #$3E
    sta HDMAEN
    rts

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
SkinBitTab:
    .dw $0001, $0002, $0004, $0008, $0010, $0020, $0040, $0080, $0100, $0200
ScoreNeed:                      ; score that unlocks birds 1-8 (OMEGA is secret)
    .dw 10, 25, 50, 100, 150, 200, 250, 300
MapBaseTab:
    .dw MAP1, MAP2
HdmaReg:                        ; split screen: BG1HOFS, BG1VOFS, BG2HOFS, BG2VOFS, BG1SC
    .db $0D, $0E, $0F, $10, $07
HdmaMode:
    .db $02, $02, $02, $02, $00
HdmaSrc:
    .db 0, 7, 14, 21, 28
OptRowPos:
    .dw (10*32+7)*2, (12*32+7)*2, (15*32+7)*2
MenuRowY:
    .db 92, 108, 124, 140, 156
SpeedTab:
    .db $40, $80, $C0           ; easy 1.25, medium 1.5, hard 1.75 px per frame
GapTab:
    .db 8, 7, 6                 ; gap height in tiles (1 player)
    .db 5, 5, 4                 ; (2 players: each half is smaller)
RangeTab:
    .db 11, 12, 13              ; 19 - gap
    .db 3, 3, 4                 ; 8 - gap
DiffBestOff:
    .dw 12, 2, 14               ; SRAM offset of each difficulty's best score
CodeSeq:
    .dw $0800, $0800, $0400, $0400, $0200, $0100, $0200, $0100, $8000, $0080
OmegaSeq:
    .dw $0200, $0200, $4000, $4000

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
StrLifeLost:
    .db 4, 10, $09
    .str "VIDA PERDIDA"
StrLivesLeft:
    .db 7, 14, $10
    .str "VIDAS RESTANTES"
StrLives:
    .db 1, 1, $00
    .str "VIDAS"
Str2Lives:
    .db 1, 2, $00
    .str "VIDAS"
StrOmegaMsg:
    .db 3, 22, $14
    .str "OMEGA BIRD DESBLOQUEADO!"

; 2-player texts (rows relative to the player's half: 0-10 sky, 11-13 ground)
StrP1:
    .db 1, 1, $08
    .str "P1"
StrP2:
    .db 1, 1, $08
    .str "P2"
Str2Ready:
    .db 11, 3, $0D
    .str "GET READY"
Str2Tap:
    .db 12, 6, $00
    .str "PRESS A TO FLAP"
Str2Pick:
    .db 12, 8, $10
    .str "<              >"
Str2GameOver:
    .db 7, 2, $09
    .str "GAME OVER"
Str2Score:
    .db 6, 5, $00
    .str "SCORE"
Str2Best:
    .db 19, 5, $00
    .str "BEST"
Str2NewBest:
    .db 11, 7, $08
    .str "NEW BEST!"
Str2NewBird:
    .db 5, 8, $14
    .str "NOVO PASSARO LIBERADO!"
Str2PressA:
    .db 8, 10, $00
    .str "PRESS A TO RETRY"
Str2Congrats:
    .db 7, 4, $0D
    .str "PARABENS!"
Str2LifeLost:
    .db 4, 4, $09
    .str "VIDA PERDIDA"
Str2LivesLeft:
    .db 7, 7, $10
    .str "VIDAS RESTANTES"

; SELECT menu (panel font, drawn over the whole screen)
StrOptTitle:
    .db 13, 8, $06
    .str "OPCOES"
StrOptReset:
    .db 9, 10, $06
    .str "RESETAR"
StrOptDiff:
    .db 9, 12, $06
    .str "DIFICULDADE"
StrOptMenu:
    .db 9, 15, $06
    .str "MENU PRINCIPAL"
StrOptHint:
    .db 7, 17, $06
    .str "B OU SELECT FECHA"
OptDiffNames:                   ; 16-byte records
    .db 9, 13, $06
    .str "<  FACIL   >"
    .db 9, 13, $06
    .str "<  MEDIO   >"
    .db 9, 13, $06
    .str "< DIFICIL  >"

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
    .db 17, 18, $10
    .str "BRONZE BIRD "
    .db 17, 18, $10
    .str "GOLD BIRD   "
    .db 17, 18, $10
    .str "FIRE BIRD   "
    .db 17, 18, $10
    .str "ICE BIRD    "
    .db 17, 18, $10
    .str "OMEGA BIRD  "
CheatNames:
    .db 17, 20, $10
    .str "[ ] INATIVA "
    .db 17, 20, $10
    .str "[X] ATIVADA "
HintTab:
    .dw Hint1, Hint2, Hint3, Hint4, Hint5, Hint6, Hint7, Hint8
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
Hint5:
    .db 3, 22, $10
    .str "BRONZE BIRD COM 150 PONTOS"
Hint6:
    .db 3, 22, $10
    .str "GOLD BIRD COM 200 PONTOS"
Hint7:
    .db 3, 22, $10
    .str "FIRE BIRD COM 250 PONTOS"
Hint8:
    .db 3, 22, $10
    .str "ICE BIRD COM 300 PONTOS"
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
Bg2Map:
    .blob bg2map

.bank 2
SprTiles:                       ; 10 birds x 2 KB, uploaded to a sprite slot when chosen
    .blob sprtiles
SkinPal:                        ; 10 birds x 16 colours
    .blob skinpal
Bg2Tiles:
    .blob bg2tiles
Bg2Tiles_end:

; audio images (generated by the builder, banks 3+)
;@APU_DATA@
