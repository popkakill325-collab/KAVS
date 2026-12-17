---
name: "KAVS — Coastal Survival UI"
description: "Quiet, warm, cinematic HUD and main menu overlay system for the low-poly coastal survival game KAVS."
---

## Overview

KAVS is a quiet, atmospheric low-poly coastal survival game. Its interface is an understated overlay that sits lightly atop the live 3D golden-hour world, never competing with the environment for attention. The world is the primary visual; the UI is secondary, restrained, and strictly anchored to the left edge so the center and right thirds remain completely open.

**Design Style:** Cinematic Minimalism — plain-text navigation, generous negative space, a single clean geometric sans-serif typeface, and a soft directional scrim from the left edge for legibility. No cards, panels, glassmorphism, neon, glow, gradient buttons, icons, news blocks, avatars, currency counters, or navigation bars.

## Colors

The palette pairs deep twilight earth tones from the shadowed shoreline with warm off-white text and a campfire-amber selection highlight (`#F2A65A`).

- **Selected Accent (`#F2A65A`):** Warm campfire orange reserved exclusively for the active/selected menu item and its leading indicator line.
- **Title Ink (`#F4EDE4`):** Warm off-white for the large "KAVS" title and primary menu text over the dark left-edge scrim.
- **Dark Surface (`#18120D` / `#130D08`):** Deep warm charcoal used for the soft left-edge readability gradient, avoiding pure black.

```yaml
colors:
  selected-accent: "#F2A65A"
  title-ink: "#F4EDE4"
  light:
    primary: "#8B5006"
    on-primary: "#FFFFFF"
    primary-container: "#F2A65A"
    on-primary-container: "#6B3C00"
    secondary: "#785839"
    on-secondary: "#FFFFFF"
    surface: "#FFF8F5"
    on-surface: "#211A15"
    on-surface-variant: "#524438"
    outline: "#857466"
  dark:
    primary: "#FFC794"
    on-primary: "#4B2800"
    primary-container: "#F2A65A"
    on-primary-container: "#6B3C00"
    secondary: "#E9BF99"
    on-secondary: "#442B10"
    surface: "#18120D"
    surface-container-lowest: "#130D08"
    surface-container-low: "#211A15"
    surface-container: "#251E19"
    on-surface: "#EDE0D7"
    on-surface-variant: "#D7C3B3"
    outline: "#9F8D7F"
```

## Typography

A single clean geometric sans-serif (**DM Sans**) is used across the entire overlay. Wide letter spacing is applied **only** to the game title (`KAVS`); all menu items, save metadata, and version numbers use natural, tight-to-neutral tracking.

```yaml
typography:
  display-lg:
    fontFamily: "DM Sans"
    fontSize: 64px
    fontWeight: 500
    lineHeight: 72px
    letterSpacing: 16px
  display-lg-mobile:
    fontFamily: "DM Sans"
    fontSize: 32px
    fontWeight: 500
    lineHeight: 40px
    letterSpacing: 8px
  title-lg:
    fontFamily: "DM Sans"
    fontSize: 28px
    fontWeight: 400
    lineHeight: 36px
    letterSpacing: 0.2px
  body-sm:
    fontFamily: "DM Sans"
    fontSize: 14px
    fontWeight: 400
    lineHeight: 20px
    letterSpacing: 0.2px
  label-sm:
    fontFamily: "DM Sans"
    fontSize: 12px
    fontWeight: 400
    lineHeight: 16px
    letterSpacing: 0.5px
```

## Layout & Spacing

Designed for a fixed **1920x1080** PC landscape viewport. All overlay elements sit strictly within the left third of the frame, aligned to a single vertical axis with a `120px` left margin (`page-margin`). The center and right two-thirds remain completely unobstructed so the golden-hour coastline and the character sitting by the campfire stay in full view.

```yaml
spacing:
  gutter-xs: 4px
  gutter-sm: 8px
  gutter-md: 16px
  gutter-lg: 24px
  gutter-xl: 32px
  section: 48px
  page-margin: 120px
  top-margin: 112px
  bottom-margin: 48px
```

## Elevation & Depth

There are no elevated cards, containers, borders, shadows, or backdrop blurs. Readability against the live 3D scene is achieved solely through a soft, wide horizontal dark gradient anchored to the left edge (`rgba(19, 13, 8, 0.78)` fading smoothly to transparent before the center of the frame).

## Shapes

Menu items are plain text with no button boxes, backgrounds, or borders. The only geometric accent is a short, thin horizontal line (`20px` wide, `1.5px` high) preceding the currently selected menu item.

```yaml
rounded:
  sm: 2px
  DEFAULT: 4px
  md: 8px
  lg: 12px
  full: 9999px
```

## Motion & Micro-interaction

Transitions are quiet, immediate, and restrained. Moving selection between menu items shifts the active label slightly to the right (`14px`) and reveals its leading thin line over `150ms ease-out`, while text color transitions to warm orange (`#F2A65A`). Nothing loops, pulses, or glows.

```yaml
motion:
  state-change:
    duration: 150ms
    delay: 0ms
    timingFunction: ease-out
  surface-enter:
    duration: 300ms
    delay: 0ms
    timingFunction: cubic-bezier(0.2, 0, 0, 1)
```

## Voice & Content Strategy

Copy is sparse, grounded, and matter-of-fact. Menu actions use standard game-menu labels in Title Case (`Continue`, `New Game`, `Settings`, `Quit`). Save-state context beneath `Continue` uses a concise middle-dot format (`Day 4 · 2 h 15 min`), and the build version sits unobtrusively in the bottom-left corner (`v0.4.2`).

## Components

Component implementations live as individual HTML sticker sheet files in
`components/`. Each file contains the canonical, styled HTML components with
`<!-- COMPONENT: name -->` comment markers. Read each file before use.

- **Button** → `@components/button.html` — `button-primary`, `button-icon`, `button-with-icon`
- **Typography** → `@components/typography.html` — `typography-display`, `typography-body`, `typography-label`
