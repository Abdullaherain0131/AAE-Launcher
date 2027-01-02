//! AAE InventoryMove (WASM api 0.2)
//! Lets the player keep walking, jumping, sneaking, and sprinting while
//! survival inventory, chests, crafting tables, furnaces, shulkers, or
//! barrels are open — while safely disabling movement inside text-input
//! screens (chat, anvil, signs, books, creative search, pause/options).

use std::sync::atomic::{AtomicBool, Ordering};

use mod_api::{
    ClientHost, Flow, Hooks, MovementInputEvent, Registrar, RegistrationContext,
    ScreenClosingEvent, ScreenKeyPressedPreEvent, ScreenKeyReleasedPreEvent, ScreenOpening,
    ScreenOpeningEvent, ScreenView, SettingChangedEvent, SettingSpec,
};

static ENABLED: AtomicBool = AtomicBool::new(true);
static IN_MOVABLE_SCREEN: AtomicBool = AtomicBool::new(false);

static KEY_W: AtomicBool = AtomicBool::new(false);
static KEY_S: AtomicBool = AtomicBool::new(false);
static KEY_A: AtomicBool = AtomicBool::new(false);
static KEY_D: AtomicBool = AtomicBool::new(false);
static KEY_JUMP: AtomicBool = AtomicBool::new(false);
static KEY_SNEAK: AtomicBool = AtomicBool::new(false);
static KEY_SPRINT: AtomicBool = AtomicBool::new(false);

fn clear_keys() {
    KEY_W.store(false, Ordering::Relaxed);
    KEY_S.store(false, Ordering::Relaxed);
    KEY_A.store(false, Ordering::Relaxed);
    KEY_D.store(false, Ordering::Relaxed);
    KEY_JUMP.store(false, Ordering::Relaxed);
    KEY_SNEAK.store(false, Ordering::Relaxed);
    KEY_SPRINT.store(false, Ordering::Relaxed);
}

fn is_movable_screen(screen: &ScreenView<'_>) -> bool {
    if screen.id != "inventory" {
        return false;
    }
    match screen.menu {
        // Never walk while typing an item rename in an anvil or command/beacon text box
        Some("minecraft:anvil") | Some("minecraft:beacon") | Some("minecraft:crafter_3x3") => false,
        _ => true,
    }
}

fn update_key(key: &str, down: bool) -> bool {
    match key {
        "key.keyboard.w" => {
            KEY_W.store(down, Ordering::Relaxed);
            true
        }
        "key.keyboard.s" => {
            KEY_S.store(down, Ordering::Relaxed);
            true
        }
        "key.keyboard.a" => {
            KEY_A.store(down, Ordering::Relaxed);
            true
        }
        "key.keyboard.d" => {
            KEY_D.store(down, Ordering::Relaxed);
            true
        }
        "key.keyboard.space" => {
            KEY_JUMP.store(down, Ordering::Relaxed);
            true
        }
        "key.keyboard.left.shift" => {
            KEY_SNEAK.store(down, Ordering::Relaxed);
            true
        }
        "key.keyboard.left.control" => {
            KEY_SPRINT.store(down, Ordering::Relaxed);
            true
        }
        _ => false,
    }
}

#[derive(Default)]
struct AaeInventoryMove;

#[mod_api::horizon_mod]
impl Hooks for AaeInventoryMove {
    fn register(&self, r: &mut dyn Registrar, _cx: &RegistrationContext) {
        let _ = r.register_setting(SettingSpec::toggle("enabled", "AAE InventoryMove Aktif", true));
    }

    fn setting_changed(&self, host: &mut dyn ClientHost, event: &mut SettingChangedEvent<'_>) {
        if event.key == "enabled" {
            let on = host.setting_bool("enabled").unwrap_or(true);
            ENABLED.store(on, Ordering::Relaxed);
            if !on {
                IN_MOVABLE_SCREEN.store(false, Ordering::Relaxed);
                clear_keys();
            }
        }
    }

    fn screen_opening(
        &self,
        _host: &dyn ClientHost,
        event: &mut ScreenOpeningEvent<'_>,
    ) -> Option<ScreenOpening> {
        let movable = ENABLED.load(Ordering::Relaxed) && is_movable_screen(event.new);
        IN_MOVABLE_SCREEN.store(movable, Ordering::Relaxed);
        if !movable {
            clear_keys();
        }
        None
    }

    fn screen_closing(&self, _host: &dyn ClientHost, _event: &mut ScreenClosingEvent<'_>) {
        IN_MOVABLE_SCREEN.store(false, Ordering::Relaxed);
        clear_keys();
    }

    fn screen_key_pressed_pre(
        &self,
        _host: &dyn ClientHost,
        event: &mut ScreenKeyPressedPreEvent<'_>,
    ) -> Flow {
        if !ENABLED.load(Ordering::Relaxed) || !is_movable_screen(event.screen) {
            IN_MOVABLE_SCREEN.store(false, Ordering::Relaxed);
            return Flow::Continue;
        }
        IN_MOVABLE_SCREEN.store(true, Ordering::Relaxed);
        update_key(event.key, true);
        Flow::Continue
    }

    fn screen_key_released_pre(
        &self,
        _host: &dyn ClientHost,
        event: &mut ScreenKeyReleasedPreEvent<'_>,
    ) -> Flow {
        if update_key(event.key, false) {
            return Flow::Continue;
        }
        Flow::Continue
    }

    fn movement_input(&self, _host: &dyn ClientHost, event: &mut MovementInputEvent) {
        if !ENABLED.load(Ordering::Relaxed) || !IN_MOVABLE_SCREEN.load(Ordering::Relaxed) {
            return;
        }
        let w = KEY_W.load(Ordering::Relaxed);
        let s = KEY_S.load(Ordering::Relaxed);
        let a = KEY_A.load(Ordering::Relaxed);
        let d = KEY_D.load(Ordering::Relaxed);
        let jump = KEY_JUMP.load(Ordering::Relaxed);
        let sneak = KEY_SNEAK.load(Ordering::Relaxed);
        let sprint = KEY_SPRINT.load(Ordering::Relaxed);

        if w || s || a || d || jump || sneak || sprint {
            event.forward_key |= w;
            event.backward_key |= s;
            event.left_key |= a;
            event.right_key |= d;
            event.jump |= jump;
            event.sneak |= sneak;
            event.sprint |= sprint;

            let f = (if event.forward_key { 1.0 } else { 0.0 })
                - (if event.backward_key { 1.0 } else { 0.0 });
            let st = (if event.left_key { 1.0 } else { 0.0 })
                - (if event.right_key { 1.0 } else { 0.0 });
            event.forward = f;
            event.strafe = st;
        }
    }
}
