//! AAE InventoryMove — Rust Mod for Horizon / AAE Minecraft 26.3
//! Allows player movement (W/A/S/D, Jump, Sneak, Sprint) while inventory or
//! container screens are open, while safely blocking movement whenever a text
//! input field (Chat, Anvil, Sign, Command Block, Search) has keyboard focus.

use serde::{Deserialize, Serialize};

#[derive(Debug, Clone, Copy, PartialEq, Eq, Serialize, Deserialize)]
pub enum ScreenKind {
    None,
    PlayerInventory,
    Container,      // Chest, Barrel, Shulker, Crafting Table, Furnace
    CreativeSearch, // Text box focused -> block WASD
    Chat,           // Text box focused -> block WASD
    AnvilOrSign,    // Text box focused -> block WASD
    PauseMenu,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct InventoryMoveConfig {
    pub enabled: bool,
    pub allow_jump: bool,
    pub allow_sneak: bool,
    pub allow_sprint: bool,
    pub allow_in_containers: bool,
    pub block_when_text_focused: bool,
}

impl Default for InventoryMoveConfig {
    fn default() -> Self {
        Self {
            enabled: true,
            allow_jump: true,
            allow_sneak: true,
            allow_sprint: true,
            allow_in_containers: true,
            block_when_text_focused: true,
        }
    }
}

#[derive(Debug, Default, Clone, Copy)]
pub struct MovementInput {
    pub forward: bool,
    pub backward: bool,
    pub left: bool,
    pub right: bool,
    pub jump: bool,
    pub sneak: bool,
    pub sprint: bool,
}

/// Core InventoryMove decision engine: returns the movement inputs that should
/// remain active while `screen` is open.
pub fn compute_active_movement(
    cfg: &InventoryMoveConfig,
    screen: ScreenKind,
    text_box_focused: bool,
    raw: MovementInput,
) -> MovementInput {
    if !cfg.enabled {
        return MovementInput::default();
    }
    if cfg.block_when_text_focused && text_box_focused {
        return MovementInput::default();
    }

    let allowed_screen = match screen {
        ScreenKind::None => true,
        ScreenKind::PlayerInventory => true,
        ScreenKind::Container => cfg.allow_in_containers,
        ScreenKind::CreativeSearch | ScreenKind::Chat | ScreenKind::AnvilOrSign | ScreenKind::PauseMenu => false,
    };

    if !allowed_screen {
        return MovementInput::default();
    }

    MovementInput {
        forward: raw.forward,
        backward: raw.backward,
        left: raw.left,
        right: raw.right,
        jump: cfg.allow_jump && raw.jump,
        sneak: cfg.allow_sneak && raw.sneak,
        sprint: cfg.allow_sprint && raw.sprint,
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn allows_wasd_in_inventory_and_chest() {
        let cfg = InventoryMoveConfig::default();
        let raw = MovementInput { forward: true, jump: true, sprint: true, ..Default::default() };
        let out = compute_active_movement(&cfg, ScreenKind::PlayerInventory, false, raw);
        assert!(out.forward && out.jump && out.sprint);

        let chest = compute_active_movement(&cfg, ScreenKind::Container, false, raw);
        assert!(chest.forward && chest.jump);
    }

    #[test]
    fn blocks_movement_when_typing_in_chat_or_search() {
        let cfg = InventoryMoveConfig::default();
        let raw = MovementInput { forward: true, left: true, ..Default::default() };
        let chat = compute_active_movement(&cfg, ScreenKind::Chat, true, raw);
        assert!(!chat.forward && !chat.left);

        let search = compute_active_movement(&cfg, ScreenKind::PlayerInventory, true, raw);
        assert!(!search.forward);
    }
}
