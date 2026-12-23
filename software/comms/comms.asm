; comms.asm - Radio Contacts 1.9 (COMMS.COM)
;
;   COMMS       stays resident and works the radio from the ship's COMMS
;               screen (32 x 12 text) and its keys, as an application of the
;               desktop (DESK.COM) if there is one: the desktop opens it and
;               BACK on the list goes back to it
;   COMMS OFF   takes it out of memory
;
; The screen lists the radio's contacts, nearest first: callsign, station
; or ship, range, and LAWS beside the station whose laws the radio holds
; (DOCK if it cleared the ship to a dock). The screen's keys move a cursor
; along the list (UP, DOWN) and choose the contact under it (SELECT): its
; options come up, and SELECT on one sends it (BACK goes back to the list).
; A station can be asked for a dock, for its laws, or (docked in one of
; its hangars) to let the ship launch; a gate to let the ship through (its
; toll paid then) or for its laws; a ship, nothing yet.
; With no pad free the station puts the ship in line: QUEUE and its place
; show where the hangar would. Its turn come, CONFIRM and the seconds left
; to do it, and the station's first option says CONFIRM DOCKING: it asks for
; a dock again.
; The keys of the screen of interest (zoom in, zoom out, sound) work as UP,
; DOWN and SELECT.
;
; Below the list: the last message the radio heard, who sent it and its
; words, and the hangar the ship is cleared to. The bottom line says what
; the laws are where the ship is: the speed limit and whose it is,
; PROTECTED ZONE inside a station's zone but outside its speed limit,
; OPEN SPACE outside the zone of the laws held, NO LAWS RECEIVED with none.
;
; On IRQ 5 (after the handlers installed before it) it looks at the keys
; every time and draws four times a second, or at once after a key.
;
; The devices (16 ports each):
;
;   150h  display card       +0 type 6   +2 segment  +4 screen table
;                            +6 screens  +8 keys pressed so far  +9 the
;                            last key (1 zoom in, 2 zoom out, 3 sound, 4 up,
;                            5 down, 6 select, 7 back)  +10 its screen;
;                            a screen (16 bytes): +0 name  +6 mode (0 text)
;                            +7 columns  +8 rows  +14 memory (offset)
;   200h  radio              +0 type 18  +2 contacts  +4 status (bit 0 it
;                            holds a station's laws, bit 1 inside their
;                            speed limit, bit 3 off, bit 4 inside their
;                            zone, bit 5 cleared to a dock, bit 7 in
;                            line for a pad)  +5 write: a
;                            request (1 laws, 2 docking, 3 launch, 4 transit, 5 market data) to the contact in
;                            +6  +8 segment  +10 the contacts' table
;                            +12 the laws  +14 the messages (offsets).
;                            A contact (16 bytes): +0 callsign (8
;                            characters)  +8 kind ('S' station, 'G' gate, 'B' beacon, 'V' vessel)
;                            +9 flags (bit 0 the laws held are its, bit 3 it
;                            cleared the ship to a dock, bit 4 it has it in
;                            line)  +10 range (10 m).
;                            The laws: +0 the station's callsign  +8 speed
;                            limit (1/8 m/s)  +15 the dock cleared to
;                            +18 the pad in it  +19 the place in line
;                            +20 the seconds to confirm (0: not its turn).
;                            A message (128 bytes, the newest first): +0
;                            who sent it  +8 the words (120 characters)

org 100h

DISPLAYS    equ 150h
RADIO       equ 200h
CRUISE      equ 220h
TYPE_DISPLAYS equ 6
TYPE_RADIO  equ 18
MARK        equ 'C'                 ; whose the screen is, in its table (+9)
DESK_LIST   equ 10Dh                ; the desktop's: where its list is
MOST_APPS   equ 6
IRQ_VECTOR  equ 0Dh
IRQ_BIT     equ 20h

COLS        equ 32
ROWS        equ 12
SHOWN       equ 5                   ; contacts listed at a time
FIRST_ROW   equ 2
MSG_ROW     equ 7                   ; who sent the last message; its words below
MSG_ROWS    equ 3
WRAP        equ 30                  ; the words' columns
LAWS_ROW    equ 11
MSG_SIZE    equ 128
DRAW_EVERY  equ 15                  ; steps between redraws (4 a second)
OPTIONS     equ 4                   ; a station's: docking, laws, launch, course
GATE_OPTIONS equ 3                  ; a gate's: transit, laws, course
BEACON_OPTIONS equ 2                  ; a beacon's: market data, course
SHIP_OPTIONS equ 1                  ; a ship's (or a wreck's beacon): course
ASK_COURSE  equ 0FFh                ; (not the radio's: the cruise generator's)
KEY_UP      equ 4
KEY_DOWN    equ 5
KEY_SELECT  equ 6
KEY_BACK    equ 7
ASK_LAWS    equ 1
ASK_DOCKING equ 2
ATTR_LABEL  equ 03h
ATTR_VALUE  equ 0Fh
ATTR_TITLE  equ 1Fh
ATTR_STATION equ 0Ah
ATTR_LAWS   equ 0Eh
ATTR_OFF    equ 0Ch
ATTR_CURSOR equ 70h

    jmp start

; ======================================================================
; The resident part
; ======================================================================

signature   db 'XPCM19'             ; 103h
old_irq     dw 0, 0                 ; 109h

on_irq:
    pushf
    call far [cs:old_irq]
    push ax
    push bx
    push cx
    push dx
    push si
    push di
    push ds
    push es
    push cs
    pop ds
    push cs
    pop es
    cld
    mov es, [card_seg]
    mov bx, [my_entry]
    cmp byte [es:bx + 9], MARK
    je .ours
    mov byte [open], 0              ; the desktop's or another's: only the keys go by
    mov dx, DISPLAYS + 8
    in al, dx
    mov [key_count], al
    jmp .later
.ours:
    cmp byte [open], 0
    jne .is_open
    mov byte [open], 1              ; just opened: the key that opened it is gone
    mov dx, DISPLAYS + 8
    in al, dx
    mov [key_count], al
    mov byte [es:bx + 6], 0         ; text
    call draw_labels
    jmp .now
.is_open:
    push cs
    pop es
    call keys
    jc .now                         ; a key: show it at once
    dec byte [countdown]
    jnz .later
.now:
    mov byte [countdown], DRAW_EVERY
    call draw
.later:
    pop es
    pop ds
    pop di
    pop si
    pop dx
    pop cx
    pop bx
    pop ax
    iret

; ---------- the keys ----------

; A key pressed for this screen since the last look: CF set if there was one
keys:
    mov dx, DISPLAYS + 8
    in al, dx
    cmp al, [key_count]
    je .none
    mov [key_count], al
    mov dx, DISPLAYS + 10
    in al, dx
    cmp al, [my_screen]
    jne .none
    dec dx
    in al, dx
    call press
    stc
    ret
.none:
    clc
    ret

; AL the key
press:
    push ax
    call refresh                    ; the list may have moved since the last drawing
    pop ax
    cmp al, KEY_UP                  ; zoom in, zoom out, sound: up, down, select
    jae .mapped
    add al, KEY_UP - 1
.mapped:
    cmp byte [mode], 0
    jne near .options
    cmp al, KEY_BACK                ; the list: back to the desktop, if there is one
    jne .list_up
    cmp byte [alone], 0
    jne near .done
    push es
    mov es, [card_seg]
    mov bx, [my_entry]
    mov byte [es:bx + 9], 0
    pop es
    ret
.list_up:
    cmp al, KEY_UP
    jne .list_down
    cmp byte [cursor], 0
    je near .done
    dec byte [cursor]
    jmp remember
.list_down:
    cmp al, KEY_DOWN
    jne .list_select
    mov ah, [cursor]
    inc ah
    cmp ah, [count]
    jae near .done
    mov [cursor], ah
    jmp remember
.list_select:
    cmp al, KEY_SELECT
    jne near .done
    cmp byte [count], 0
    je near .done
    call remember
    mov byte [mode], 1
    mov byte [option], 0
    mov byte [options], OPTIONS
    cmp byte [sel_kind], 'S'
    je .counted
    mov byte [options], GATE_OPTIONS
    cmp byte [sel_kind], 'G'
    je .counted
    mov byte [options], BEACON_OPTIONS
    cmp byte [sel_kind], 'B'
    je .counted
    mov byte [options], SHIP_OPTIONS
.counted:
    ret
.options:
    cmp al, KEY_BACK
    je .to_list
    cmp al, KEY_UP
    jne .option_down
    cmp byte [option], 0
    je .done
    dec byte [option]
    ret
.option_down:
    cmp al, KEY_DOWN
    jne .option_select
    mov ah, [option]
    inc ah
    cmp ah, [options]
    jae .done
    mov [option], ah
    ret
.option_select:
    cmp al, KEY_SELECT
    jne .done
    mov al, ASK_COURSE              ; a ship's one option: steer for it
    cmp byte [sel_kind], 'S'
    je .asked
    cmp byte [sel_kind], 'G'
    je .asked
    cmp byte [sel_kind], 'B'
    jne .send
.asked:
    mov bl, [option]                ; what the option asks
    xor bh, bh
    mov al, [asks + bx]
    cmp byte [sel_kind], 'G'
    jne .not_gate
    mov al, [gate_asks + bx]
.not_gate:
    cmp byte [sel_kind], 'B'
    jne .send
    mov al, [beacon_asks + bx]
.send:
    cmp al, ASK_COURSE
    je .course
    mov ah, al
    mov dx, RADIO + 6               ; to the contact under the cursor
    mov al, [cursor]
    out dx, al
    dec dx
    mov al, ah
    out dx, al
    jmp .to_list
.course:
    mov dx, CRUISE + 8              ; steer for the contact under the cursor
    mov al, [cursor]
    out dx, al
.to_list:
    mov byte [mode], 0
.done:
    ret

; The contact under the cursor: its callsign and kind into sel_name, sel_kind
remember:
    push ds
    mov dx, RADIO + 10
    in ax, dx
    mov si, ax
    mov al, [cursor]
    mov ah, 16
    mul ah
    add si, ax
    mov di, sel_name
    mov ds, [table_seg]
    mov cx, 9
    rep movsb
    pop ds
    ret

; The list as the radio has it now, the cursor on the remembered contact
refresh:
    mov dx, RADIO + 2
    in al, dx
    cmp al, 16
    jbe .counted
    mov al, 16
.counted:
    mov [count], al
    mov dx, RADIO + 8
    in ax, dx
    mov [table_seg], ax
    jmp follow

; The cursor follows the remembered contact as the list's order changes; one
; gone leaves the cursor where it was, within the list
follow:
    push es
    mov al, [count]
    test al, al
    jz .empty
    mov dx, RADIO + 10
    in ax, dx
    mov bx, ax
    mov es, [table_seg]
    xor cx, cx
.next:
    mov si, sel_name
    mov di, bx
    push cx
    mov cx, 8
    repe cmpsb
    pop cx
    je .found
    add bx, 16
    inc cx
    cmp cl, [count]
    jb .next
    mov al, [count]                 ; gone
    dec al
    cmp [cursor], al
    jbe .kept
    mov [cursor], al
.kept:
    mov byte [mode], 0
    pop es
    jmp remember
.found:
    mov [cursor], cl
    pop es
    ret
.empty:
    mov byte [cursor], 0
    mov byte [mode], 0
    pop es
    ret

; ---------- the screen ----------

draw:
    mov dx, RADIO + 4
    in al, dx
    mov [status], al
    call refresh

    mov es, [screen_seg]
    mov di, FIRST_ROW * COLS * 2    ; clear all but the title and the heading
    mov cx, (ROWS - FIRST_ROW) * COLS
    mov ax, (ATTR_LABEL << 8) | ' '
    rep stosw
    cmp byte [mode], 0
    jne .options
    call draw_list
    jmp .rest
.options:
    call draw_options
.rest:
    call draw_message
    jmp draw_laws

draw_list:
    mov al, [cursor]                ; the first shown keeps the cursor in sight
    sub al, SHOWN - 1
    jnc .top
    xor al, al
.top:
    mov [shown], al
    mov cl, [count]
    sub cl, al
    xor ch, ch
    cmp cx, SHOWN
    jbe .many
    mov cx, SHOWN
.many:
    mov dx, RADIO + 10
    in ax, dx
    mov si, ax
    mov al, [shown]
    mov ah, 16
    mul ah
    add si, ax
    mov bx, FIRST_ROW * COLS * 2
.contact:
    jcxz .done
    call fetch
    push cx
    push si
    call show_contact
    mov al, [shown]
    cmp al, [cursor]
    jne .plain
    lea di, [bx + 1]                ; the cursor's row: inverse
    mov cx, COLS
.bar:
    mov byte [es:di], ATTR_CURSOR
    add di, 2
    loop .bar
.plain:
    pop si
    pop cx
    inc byte [shown]
    add bx, COLS * 2
    dec cx
    jmp .contact
.done:
    ret

; The contact in entry, on the row at ES:BX
show_contact:
    lea di, [bx + 1 * 2]
    mov ah, ATTR_VALUE
    cmp byte [entry + 8], 'V'
    je .name
    mov ah, ATTR_STATION
.name:
    call put_name
    lea di, [bx + 11 * 2]
    mov al, [entry + 8]
    call kind_name
.kind:
    mov ah, ATTR_LABEL
    call put_text
    lea di, [bx + 18 * 2]
    mov ax, [entry + 10]
    call put_km
    lea di, [bx + 27 * 2]
    mov ah, ATTR_LAWS
    mov si, s_dock
    test byte [entry + 9], 8
    jnz .flag
    mov si, s_laws
    test byte [entry + 9], 1
    jz .done
.flag:
    call put_text
.done:
    ret

; The chosen contact and what can be sent to it
draw_options:
    mov di, (FIRST_ROW * COLS + 1) * 2
    mov si, sel_name
    mov cx, 8
    mov ah, ATTR_STATION
.name:
    lodsb
    stosw
    loop .name
    add di, 2 * 2
    mov al, [sel_kind]
    call kind_name
    mov ah, ATTR_LABEL
    call put_text
    cmp byte [sel_kind], 'S'
    je .station
    cmp byte [sel_kind], 'G'
    je .gate
    cmp byte [sel_kind], 'B'
    je .beacon
    mov di, ((FIRST_ROW + 1) * COLS + 1) * 2
    mov si, s_course
    xor dl, dl
    call put_option
    jmp .hint
.beacon:
    mov di, ((FIRST_ROW + 1) * COLS + 1) * 2
    mov si, s_data
    xor dl, dl
    call put_option
    mov di, ((FIRST_ROW + 2) * COLS + 1) * 2
    mov si, s_course
    mov dl, 1
    call put_option
    jmp .hint
.gate:
    mov di, ((FIRST_ROW + 1) * COLS + 1) * 2
    mov si, s_transit
    xor dl, dl
    call put_option
    mov di, ((FIRST_ROW + 2) * COLS + 1) * 2
    mov si, s_option1
    mov dl, 1
    call put_option
    mov di, ((FIRST_ROW + 3) * COLS + 1) * 2
    mov si, s_course
    mov dl, 2
    call put_option
    jmp .hint
.station:
    call turn
    mov si, s_option0
    jz .ask
    mov si, s_confirm               ; a pad is kept for the ship
.ask:
    mov di, ((FIRST_ROW + 1) * COLS + 1) * 2
    xor dl, dl
    call put_option
    mov di, ((FIRST_ROW + 2) * COLS + 1) * 2
    mov si, s_option1
    mov dl, 1
    call put_option
    mov di, ((FIRST_ROW + 3) * COLS + 1) * 2
    mov si, s_option2
    mov dl, 2
    call put_option
    mov di, ((FIRST_ROW + 4) * COLS + 1) * 2
    mov si, s_course
    mov dl, 3
    jmp put_option
.hint:
    mov di, ((FIRST_ROW + 4) * COLS + 1) * 2
    mov si, s_hint
    mov ah, ATTR_LABEL
    jmp put_text

; ZF clear if it is the ship's turn for a pad at the station under the cursor
turn:
    push es
    mov es, [table_seg]
    mov dx, RADIO + 10
    in ax, dx
    mov si, ax
    mov al, [cursor]
    mov ah, 16
    mul ah
    add si, ax
    test byte [es:si + 9], 16       ; it has the ship in line
    jz .done
    mov dx, RADIO + 12
    in ax, dx
    mov si, ax
    cmp byte [es:si + 20], 0        ; and waits for it to confirm
.done:
    pop es
    ret

; AL a contact's kind: SI the word for it
kind_name:
    mov si, s_station
    cmp al, 'S'
    je .done
    mov si, s_gate
    cmp al, 'G'
    je .done
    mov si, s_beacon
    cmp al, 'B'
    je .done
    mov si, s_ship
.done:
    ret

; DS:SI an option's words, DL its number, at ES:DI
put_option:
    mov ah, ATTR_VALUE
    cmp dl, [option]
    jne .text
    mov ah, ATTR_CURSOR
.text:
    jmp put_text

; The last message: who sent it, its words wrapped on whole words
draw_message:
    mov dx, RADIO + 14
    in ax, dx
    mov si, ax
    push es
    push ds
    push cs
    pop es
    mov di, msg
    mov ds, [table_seg]
    mov cx, MSG_SIZE / 2
    rep movsw
    pop ds
    pop es
    cmp byte [msg], ' '             ; no one: nothing heard yet
    je .done
    mov di, (MSG_ROW * COLS + 1) * 2
    mov si, msg
    mov cx, 8
    mov ah, ATTR_LAWS
.from:
    lodsb
    stosw
    loop .from
    mov si, msg + 8
    mov bx, ((MSG_ROW + 1) * COLS + 1) * 2
    mov dx, MSG_ROWS
.row:
    cmp si, msg + MSG_SIZE
    jae .done
    cmp byte [si], ' '              ; no spaces at a row's start
    jne .start
    inc si
    jmp .row
.start:
    mov cx, msg + MSG_SIZE
    sub cx, si
    cmp cx, WRAP
    jbe .take                       ; the rest fits
    mov cx, WRAP
    cmp byte [si + WRAP], ' '
    je .take                        ; a whole word ends at the edge
    mov di, si                      ; back to the last space
    add di, WRAP - 1
.back:
    cmp di, si
    je .take                        ; one word longer than the row: cut it
    cmp byte [di], ' '
    je .space
    dec di
    jmp .back
.space:
    mov cx, di
    sub cx, si
.take:
    mov di, bx
    mov ah, ATTR_VALUE
.char:
    lodsb
    stosw
    loop .char
    add bx, COLS * 2
    dec dx
    jnz .row
.done:
    ret

; The bottom line: the laws where the ship is; and the dock it is cleared to, or its place in line
draw_laws:
    test byte [status], 32
    jnz .docked
    test byte [status], 128
    jz .no_dock
    mov dx, RADIO + 12
    in ax, dx
    mov si, ax
    call fetch
    mov di, (MSG_ROW * COLS + 17) * 2
    mov si, s_queue
    mov ah, ATTR_STATION
    mov bl, [entry + 19]
    cmp byte [entry + 20], 0
    je .in_line
    mov si, s_confirm_in            ; its turn: the seconds left
    mov ah, ATTR_LAWS
    mov bl, [entry + 20]
.in_line:
    call put_text
    mov al, bl
    xor ah, ah
    call put_uint
    jmp .no_dock
.docked:
    mov dx, RADIO + 12
    in ax, dx
    mov si, ax
    call fetch
    mov di, (MSG_ROW * COLS + 17) * 2
    mov si, s_hangar
    mov ah, ATTR_STATION
    call put_text
    mov al, [entry + 15]
    xor ah, ah
    call put_uint
    mov al, [entry + 18]            ; and the pad in it
    test al, al
    jz .no_dock
    push ax
    add di, 2
    mov si, s_pad
    mov ah, ATTR_STATION
    call put_text
    pop ax
    xor ah, ah
    call put_uint
.no_dock:
    mov di, (LAWS_ROW * COLS + 1) * 2
    mov al, [status]
    test al, 8
    jz .on
    mov si, s_off
    mov ah, ATTR_OFF
    jmp put_text
.on:
    test al, 2
    jnz .limit
    mov si, s_zone
    test al, 16
    jnz .zone
    mov si, s_no_laws
    test al, 1
    jz .say
    mov si, s_open
.say:
    mov ah, ATTR_LABEL
    jmp put_text
.zone:
    mov ah, ATTR_LABEL
    call put_text
    jmp .whose
.limit:
    mov si, s_limit
    mov ah, ATTR_LABEL
    call put_text
    mov dx, RADIO + 12
    in ax, dx
    mov si, ax
    call fetch
    mov ax, [entry + 8]             ; 1/8 m/s
    mov cl, 3
    shr ax, cl
    call put_uint
    mov si, s_ms
    mov ah, ATTR_LABEL
    call put_text
.whose:
    mov dx, RADIO + 12
    in ax, dx
    mov si, ax
    call fetch
    mov ah, ATTR_STATION
    jmp put_name

; 16 bytes at table_seg:SI into entry (and the 6 after, for the laws' dock, pad and line); SI past the 16
fetch:
    push es
    push ds
    push di
    push cx
    push cs
    pop es
    mov di, entry
    mov ds, [table_seg]
    mov cx, 11
    rep movsw
    sub si, 6
    pop cx
    pop di
    pop ds
    pop es
    ret

; The callsign in entry (8 characters) with attribute AH, at ES:DI
put_name:
    mov si, entry
    mov cx, 8
.char:
    lodsb
    stosw
    loop .char
    ret

; AX a range in 10 m, at ES:DI: kilometres with a tenth, right-aligned in
; 6 columns
put_km:
    push bx
    xor dx, dx
    mov cx, 10
    div cx                          ; tenths of a kilometre
    add di, 10
    xor bl, bl
.digit:
    xor dx, dx
    div cx
    add dl, '0'
    mov dh, ATTR_VALUE
    mov [es:di], dx
    sub di, 2
    inc bl
    cmp bl, 1
    jne .more
    mov word [es:di], (ATTR_VALUE << 8) | '.'
    sub di, 2
    jmp .digit                      ; a digit before the point, always
.more:
    test ax, ax
    jnz .digit
    pop bx
    ret

; AX unsigned at ES:DI, left-aligned; DI past it
put_uint:
    mov cx, 10
    xor bx, bx
.divide:
    xor dx, dx
    div cx
    push dx
    inc bx
    test ax, ax
    jnz .divide
.emit:
    pop ax
    add al, '0'
    mov ah, ATTR_VALUE
    stosw
    dec bx
    jnz .emit
    ret

; DS:SI ASCIIZ with attribute AH, at ES:DI
put_text:
    lodsb
    test al, al
    jz .done
    stosw
    jmp put_text
.done:
    ret

s_station   db 'STATION', 0
s_gate      db 'GATE', 0
s_beacon      db 'BEACON', 0
s_ship      db 'SHIP', 0
s_laws      db 'LAWS', 0
s_dock      db 'DOCK', 0
s_hangar    db 'HANGAR ', 0
s_pad       db 'PAD ', 0
s_queue     db 'QUEUE ', 0
s_confirm_in db 'CONFIRM ', 0
s_limit     db 'SPEED LIMIT ', 0
s_ms        db ' m/s  ', 0
s_zone      db 'PROTECTED ZONE  ', 0
s_open      db 'OPEN SPACE: NO LIMIT', 0
s_no_laws   db 'NO LAWS RECEIVED', 0
s_off       db 'RADIO OFF', 0
s_option0   db ' REQUEST DOCKING              ', 0
s_confirm   db ' CONFIRM DOCKING              ', 0
s_option1   db ' REQUEST LAWS                 ', 0
s_option2   db ' REQUEST LAUNCH               ', 0
s_course    db ' SET COURSE                   ', 0
asks        db 2, 1, 3, ASK_COURSE  ; what each option asks: docking, laws, launch, course
s_transit   db ' REQUEST TRANSIT              ', 0
gate_asks   db 4, 1, ASK_COURSE     ; a gate's: transit, laws, course
s_data      db ' REQUEST DATA                 ', 0
beacon_asks   db 5, ASK_COURSE        ; a beacon's: market data, course
s_hint      db 'SELECT: SEND   BACK: LIST', 0
s_title     db 'RADIO 1.9', 0
s_header    db 'CALLSIGN  KIND       KM', 0

card_seg    dw 0
my_entry    dw 0
open        db 0
alone       db 0                    ; no desktop: the screen is always ours
countdown   db 1
key_count   db 0
my_screen   db 0FFh
mode        db 0                    ; 0 the list, 1 the chosen contact's options
cursor      db 0
option      db 0
options     db 0                    ; how many the chosen contact has
count       db 0
shown       db 0
status      db 0
screen_seg  dw 0
table_seg   dw 0
sel_name    times 8 db ' '          ; the contact under the cursor
sel_kind    db 0                    ; (right after its callsign)
entry       times 22 db 0
msg         times MSG_SIZE db 0

draw_labels:
    push es
    mov es, [screen_seg]
    xor di, di
    mov ax, (ATTR_LABEL << 8) | ' '
    mov cx, COLS * ROWS
    rep stosw
    xor di, di
    mov ax, (ATTR_TITLE << 8) | ' '
    mov cx, COLS
    rep stosw
    mov di, 1 * 2
    mov si, s_title
    mov ah, ATTR_TITLE
    call put_text
    mov di, (1 * COLS + 1) * 2
    mov si, s_header
    mov ah, ATTR_LABEL
    call put_text
    pop es
    ret

; ---- the icon (tools/desk_art.py) ----
icon
            db 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255
            db 255, 254, 191, 255, 255, 255, 175, 255, 255, 250, 255, 255, 255, 255, 235, 255
            db 255, 235, 247, 255, 255, 247, 250, 255, 255, 171, 213, 255, 255, 213, 250, 191
            db 255, 175, 215, 255, 255, 245, 254, 191, 255, 175, 95, 252, 15, 253, 126, 191
            db 254, 191, 95, 192, 0, 253, 127, 175, 254, 189, 127, 193, 80, 255, 95, 175
            db 254, 189, 127, 5, 84, 63, 95, 175, 254, 189, 127, 5, 84, 63, 95, 175
            db 254, 189, 127, 5, 84, 63, 95, 175, 254, 189, 127, 193, 80, 255, 95, 175
            db 254, 191, 95, 192, 0, 253, 127, 175, 255, 175, 95, 252, 15, 253, 126, 191
            db 255, 175, 215, 250, 171, 245, 254, 191, 255, 171, 213, 250, 171, 213, 250, 191
            db 255, 235, 247, 234, 170, 247, 250, 255, 255, 250, 255, 234, 234, 255, 235, 255
            db 255, 254, 191, 170, 234, 191, 175, 255, 255, 255, 255, 171, 250, 191, 255, 255
            db 255, 255, 254, 171, 250, 175, 255, 255, 255, 255, 254, 175, 254, 175, 255, 255
            db 255, 255, 250, 175, 254, 171, 255, 255, 255, 255, 250, 170, 170, 171, 255, 255
            db 255, 255, 234, 170, 170, 170, 255, 255, 255, 255, 234, 255, 255, 234, 255, 255
            db 255, 255, 170, 255, 255, 234, 191, 255, 255, 255, 171, 255, 255, 250, 191, 255
            db 255, 254, 171, 255, 255, 250, 175, 255, 255, 255, 255, 255, 255, 255, 255, 255
; ---- end of the icon ----

resident_end:

; ======================================================================
; Installing and removing
; ======================================================================

start:
    mov si, 81h
.blank:
    lodsb
    cmp al, ' '
    je .blank
    and al, 0DFh
    cmp al, 'O'
    jne install
    jmp remove

install:
    call find_resident
    jne .not_yet
    mov dx, msg_already
    jmp quit_message
.not_yet:
    mov dx, RADIO
    in al, dx
    cmp al, TYPE_RADIO
    je .radio
    mov dx, msg_no_radio
    jmp quit_message
.radio:
    mov dx, DISPLAYS
    in al, dx
    cmp al, TYPE_DISPLAYS
    jne .no_screen
    mov si, n_comms
    call find_screen
    jc .no_screen
    cmp byte [es:bx + 7], COLS
    jne .no_screen
    cmp byte [es:bx + 8], ROWS
    jae .screen
.no_screen:
    mov dx, msg_no_screen
    jmp quit_message
.screen:
    mov dx, DISPLAYS + 4            ; its place in the table: its keys say it
    in ax, dx
    mov cx, bx
    sub cx, ax
    mov al, cl
    mov cl, 4
    shr al, cl
    mov [my_screen], al
    mov dx, DISPLAYS + 8
    in al, dx
    mov [key_count], al
    mov [card_seg], es
    mov [my_entry], bx
    mov ax, [es:bx + 14]
    mov cl, 4
    shr ax, cl
    mov cx, es
    add ax, cx
    mov [screen_seg], ax
    mov dx, RADIO + 8
    in ax, dx
    mov [table_seg], ax
    call join_desk

    mov ax, 3500h + IRQ_VECTOR
    int 21h
    mov [old_irq], bx
    mov [old_irq + 2], es
    mov dx, on_irq
    mov ax, 2500h + IRQ_VECTOR
    int 21h
    in al, 21h
    and al, 0FFh - IRQ_BIT
    out 21h, al

    mov es, [2Ch]
    mov ah, 49h
    int 21h
    mov dx, msg_installed
    mov ah, 09h
    int 21h
    mov dx, (resident_end - $$ + 100h + 15) / 16
    mov ax, 3100h
    int 21h

remove:
    call find_resident
    je .found
    mov dx, msg_not_running
    jmp quit_message
.found:
    call unlink                     ; out of the IRQ 5 chain, wherever it is
    push es
    call leave_desk
    pop es
    push es                         ; the screen back to the desktop
    mov bx, [es:my_entry]
    mov es, [es:card_seg]
    mov byte [es:bx + 9], 0
    pop es
    mov ah, 49h
    int 21h
    mov dx, msg_removed
    jmp quit_message

; Looks for the resident copy along the IRQ 5 chain, through the ship's
; other programs (each keeps its signature, 'XP' and four more, at 103h
; and the handler it calls at 109h, as this one does): ZF set and ES its
; segment if found, [prev_seg] the program before it (0: it is first).
; A program in the way that is not a ship's ends the search.
find_resident:
    mov word [prev_seg], 0
    mov ax, 3500h + IRQ_VECTOR
    int 21h
.next:
    mov si, signature
    mov di, si
    mov cx, 6
    repe cmpsb
    je .done
    cmp word [es:103h], 'XP'        ; another of the ship's programs
    jne .no
    mov [prev_seg], es
    les bx, [es:109h]               ; the one it calls
    mov ax, es
    or ax, bx
    jnz .next
.no:
    or al, 1                        ; ZF = 0
.done:
    ret

; Takes the resident copy (ES) out of the IRQ 5 chain, wherever it is in
; it: the program before it calls what it called, or the vector does
unlink:
    push ds
    cli
    mov ax, [es:old_irq]
    mov dx, [es:old_irq + 2]
    cmp word [prev_seg], 0
    je .first
    mov ds, [prev_seg]
    mov [109h], ax
    mov [10Bh], dx
    jmp .done
.first:
    mov ds, dx
    mov dx, ax
    mov ax, 2500h + IRQ_VECTOR
    int 21h
.done:
    sti
    pop ds
    ret

prev_seg    dw 0

; The desktop along the chain: ES its segment, BX its list, or CF set
find_desk:
    mov ax, 3500h + IRQ_VECTOR
    int 21h
.next:
    cmp word [es:103h], 'XP'
    jne .none
    mov si, s_desk
    mov di, 103h
    mov cx, 6
    repe cmpsb
    je .found
    les bx, [es:109h]
    jmp .next
.found:
    mov bx, [es:DESK_LIST]
    clc
    ret
.none:
    stc
    ret

; On the desktop's list, or alone with the screen if there is no room or desktop
join_desk:
    push es
    call find_desk
    jc .alone
    mov di, bx
    mov cx, MOST_APPS
.slot:
    add di, 16
    cmp byte [es:di], 0
    je .free
    loop .slot
.alone:
    pop es
    mov byte [alone], 1
    push es
    mov es, [card_seg]
    mov bx, [my_entry]
    mov byte [es:bx + 9], MARK
    pop es
    ret
.free:
    push di
    inc di
    mov si, s_app
    mov cx, 6
    rep movsb
    pop di
    mov word [es:di + 12], icon
    mov [es:di + 14], cs
    mov byte [es:di], MARK
    inc byte [es:bx]                ; the list changed
    pop es
    ret

; Off the desktop's list
leave_desk:
    call find_desk
    jc .done
    mov di, bx
    mov cx, MOST_APPS
.slot:
    add di, 16
    cmp byte [es:di], MARK
    je .found
    loop .slot
    ret
.found:
    mov byte [es:di], 0
    inc byte [es:bx]
.done:
    ret

s_desk      db 'XPDK10'
s_app       db 'Comms', 0

; DS:SI a screen's name (6 characters): CF clear and ES:BX its entry in
; the display card's screen table, or CF set if the ship has no such screen
find_screen:
    mov dx, DISPLAYS + 2
    in ax, dx
    mov es, ax
    mov dx, DISPLAYS + 4
    in ax, dx
    mov bx, ax
    mov dx, DISPLAYS + 6
    in al, dx
    xor ah, ah
    mov cx, ax
.next:
    jcxz .missing
    dec cx
    push cx
    push si
    mov di, bx
    mov cx, 6
    repe cmpsb
    pop si
    pop cx
    je .found
    add bx, 16
    jmp .next
.missing:
    stc
    ret
.found:
    clc
    ret

n_comms     db 'COMMS '

quit_message:
    mov ah, 09h
    int 21h
    mov ax, 4C01h
    int 21h

msg_installed   db 'Radio resident: contacts on the COMMS screen.', 13, 10, '$'
msg_already     db 'Radio program is already resident.', 13, 10, '$'
msg_not_running db 'Radio program is not resident, or a program that is not', 13, 10
                db "one of the ship's took IRQ 5 after it.", 13, 10, '$'
msg_removed     db 'Radio program removed.', 13, 10, '$'
msg_no_radio    db 'COMMS: the ship has no radio.', 13, 10, '$'
msg_no_screen   db 'COMMS: the ship has no COMMS screen (32 x 12).', 13, 10, '$'
