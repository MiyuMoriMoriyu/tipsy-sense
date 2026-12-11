local VERSION = "1.2.1"
local DRINK = "/Script/Bacchus.BCS_DrinkerStatusComponent:Drink"
local SLICE = "/Script/Bacchus.BCS_MaterialLibrary:GetTextureArraySliceForFrame"
local SIP = "/Game/Bacchus/Art/Character/Player/Media/T2DArray_Player_Drink.T2DArray_Player_Drink"
local CHEER = "GA_MainGameState_Cheer_C"
local SIP_FRAME = 19
local WON = "GA_MainGameState_BustBartender_C"
local MAX_LINES = 20000
local LEAVE_TICKS = 3
local AWAKE_TICKS = 3

local dir = debug.getinfo(1, "S").source:sub(2):gsub("\\", "/"):match("^(.*/)Scripts/")
local path = dir .. "events.log"
local alivePath = dir .. "app.alive"

local file, lines, seq = nil, 0, 0
local hooked, ids, before = false, {}, nil
local sipAddr, sipLast, cheer, sent = nil, nil, nil, nil
local awake, seen, primed, ticks, freshTick = false, nil, false, 0, -100
local inDuel, missing, paused, won = false, 0, false, false
local statics

local function emit(body)
    if not file or lines >= MAX_LINES then
        if file then file:close() end
        file = io.open(path, "w")
        lines = 0
    end
    if not file then return end
    seq = seq + 1
    file:write(string.format('{"n":%d,%s}\n', seq, body))
    file:flush()
    lines = lines + 1
end

local function emitDrink(abv)
    emit(string.format('"e":"drink","abv":%d,"t":%.3f', abv, os.clock()))
end

local function emitVomit()
    emit(string.format('"e":"vomit","t":%.3f', os.clock()))
end

local function valid(o)
    return o and o:IsValid() and o or nil
end

local function playerStatus()
    local mg = valid(FindFirstOf("BCS_MainGameSubsystem"))
    if not (mg and mg.Player:IsValid()) then return nil end
    return mg.Player.DrinkerStatus
end

local function isPaused()
    statics = valid(statics) or StaticFindObject("/Script/Engine.Default__GameplayStatics")
    local pc = valid(FindFirstOf("PlayerController"))
    if pc and statics:IsGamePaused(pc) then return true end
    local us = valid(FindFirstOf("BCS_UserSettingsSubsystem"))
    return us ~= nil and us:IsGameMenuOpen() == true
end

local function activeStates()
    local set, any = {}, false
    for _, o in ipairs(FindAllOf("BCS_MainGameStateAbility") or {}) do
        if o:IsValid() and o.bIsActive then
            local name = o:GetClass():GetFName():ToString()
            set[name] = true
            any = true
            if name == CHEER then cheer = o end
        end
    end
    return set, any
end

local function activeCheer()
    if cheer and cheer:IsValid() and cheer.bIsActive then return cheer end
    for _, o in ipairs(FindAllOf(CHEER) or {}) do
        if o:IsValid() and o.bIsActive then
            cheer = o
            return o
        end
    end
end

local function predict(c)
    local mult, total = {}, 0
    c["Effect to Drink Player"]:ForEach(function(i, e) mult[i] = e:get().Multiplier end)
    c["Drink Datas Player"]:ForEach(function(i, e)
        local d = e:get()
        if d:IsValid() then total = total + d.Alcohol * (mult[i] or 1) end
    end)
    return math.floor(total + 0.5)
end

local function onSip(ctx, tex, frame)
    if not (awake and inDuel and sipAddr) or tex:get():GetAddress() ~= sipAddr then return end
    local f, last = frame:get(), sipLast
    sipLast = f
    if f < SIP_FRAME or (last and last >= SIP_FRAME) then return end
    local c, st = activeCheer(), playerStatus()
    if not (c and st) then return end
    local abv = predict(c)
    sent = { abv = abv, vomit = abv > 0 and st.AlcoholCurrent + abv > st.AlcoholMax }
    if sent.vomit then
        emitVomit()
    elseif abv > 0 then
        emitDrink(abv)
    end
end

local function onDrinkPre(ctx)
    before = nil
    if not awake then return end
    local st = ctx:get()
    local mine = playerStatus()
    if mine and mine:GetAddress() == st:GetAddress() then
        before = { addr = st:GetAddress(), alcohol = st.AlcoholCurrent, busted = st.bBusted }
    end
end

local function onDrinkPost(ctx)
    local b = before
    before = nil
    if not awake then return end
    local st = ctx:get()
    if not b or b.addr ~= st:GetAddress() then return end
    local s = sent
    sent = nil
    if st.bBusted and not b.busted then
        if not (s and s.vomit) then emitVomit() end
        return
    end
    local abv = math.floor(st.AlcoholCurrent - b.alcohol + 0.5)
    if abv > 0 and (not s or s.vomit or s.abv ~= abv) then emitDrink(abv) end
end

local function guarded(fn)
    return function(...)
        local ok, err = pcall(fn, ...)
        if not ok then print("[TipsySense] " .. tostring(err) .. "\n") end
    end
end

local function disarm()
    for i = #ids, 1, -1 do
        local h = ids[i]
        if pcall(UnregisterHook, h[1], h[2], h[3]) then table.remove(ids, i) end
    end
    hooked = #ids > 0
end

local function hook(fnPath, pre, post)
    local fn = StaticFindObject(fnPath)
    if not (fn and fn:IsValid()) then return false end
    local ok, a, b = pcall(RegisterHook, fnPath, guarded(pre), post and guarded(post) or nil)
    if ok then ids[#ids + 1] = { fnPath, a, b } end
    return ok
end

local function arm()
    if hook(DRINK, onDrinkPre, onDrinkPost) and hook(SLICE, onSip) then
        hooked = true
    else
        disarm()
    end
end

local function appOpen()
    local f = io.open(alivePath, "r")
    local c = f and f:read("a")
    if f then f:close() end
    if c and c ~= "" and c ~= seen then
        if primed then freshTick = ticks end
        seen = c
    end
    primed = true
    return ticks - freshTick <= AWAKE_TICKS
end

local function wake()
    awake = true
    emit(string.format('"e":"hello","v":"%s"', VERSION))
end

local function sleep()
    awake = false
    before, sent, sipLast, cheer = nil, nil, nil, nil
    disarm()
    if file then file:close() end
    file, lines = nil, 0
    inDuel, missing, paused, won = false, 0, false, false
end

local function stop(why)
    emit(string.format('"e":"stop","why":"%s"', why))
end

local function tick()
    ticks = ticks + 1
    if not appOpen() then
        if awake then sleep() end
        return
    end
    if not awake then wake() end
    if not hooked then arm() end
    local tex = valid(StaticFindObject(SIP))
    sipAddr = tex and tex:GetAddress() or nil
    local states, any = activeStates()
    if any then
        missing = 0
        inDuel = true
    elseif inDuel then
        missing = missing + 1
        if missing >= LEAVE_TICKS then
            inDuel = false
            sent, sipLast, cheer = nil, nil, nil
            stop("left")
        end
    end
    local z = isPaused()
    if z and not paused then stop("pause") end
    paused = z
    local w = states[WON] == true
    if w and not won then stop("won") end
    won = w
    emit(string.format('"e":"hb","duel":%s', tostring(inDuel)))
end

LoopInGameThreadWithDelay(1000, guarded(tick))
print("[TipsySense] ready\n")
