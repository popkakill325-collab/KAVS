---
name: "KAVS — Coastal Survival"
description: "Atmospheric, restrained low-poly survival game UI system built around sunlit coastal landscapes, carved serif typography, and unobtrusive translucent overlays."
---

## Overview

KAVS is a low-poly 3D open-world survival game set across sunlit coastal coves, pine-covered ridges, and rocky headlands. The interface is atmospheric, natural, elegant, and restrained—designed so the game world remains the dominant experience. UI elements float lightly over subtle dark translucent edge scrims without opaque panels, RPG frames, or heavy borders.

The design pairs monumental carved serif headings (**Cinzel**) with clean humanist sans-serif metadata (**Commissioner**) and monospace technical readouts (**Source Code Pro**).

## Colors

The palette draws directly from KAVS's sunlit coastal cove: warm golden-hour amber (`#F2C36F`) for active highlights and focus states, mist-ivory (`#DEE4DD`) for primary menu typography, and deep pine-slate (`#0F1511`) for subtle readability scrims.

- **Primary:** Warm sunlit gold used for active menu selection indicators, subtle decorative flourishes, and focus states.
- **Surface & Scrims:** Deep pine-slate neutrals used sparingly in translucent edge gradients so text remains effortless to read against bright sky and terrain.

```yaml
colors:
  accent: "#D4A857"
  light:
    primary: "#7B580B"
    on-primary: "#FFFFFF"
    primary-container: "#D4A857"
    on-primary-container: "#583D00"
    secondary: "#6F5C3B"
    on-secondary: "#FFFFFF"
    secondary-container: "#F9DFB5"
    on-secondary-container: "#756240"
    tertiary: "#3F5F91"
    on-tertiary: "#FFFFFF"
    background: "#F5FBF4"
    on-background: "#171D19"
    surface: "#F5FBF4"
    surface-container-low: "#EFF5EE"
    surface-container: "#EAEFE9"
    surface-container-high: "#E4EAE3"
    on-surface: "#171D19"
    on-surface-variant: "#4E4638"
    outline: "#807666"
    outline-variant: "#D2C5B3"
    error: "#BA1A1A"
    on-error: "#FFFFFF"
    scrim: "#000000"
  dark:
    primary: "#F2C36F"
    on-primary: "#422D00"
    primary-container: "#D4A857"
    on-primary-container: "#583D00"
    secondary: "#DCC39B"
    on-secondary: "#3D2E11"
    secondary-container: "#584628"
    on-secondary-container: "#CDB58E"
    tertiary: "#AFCBFF"
    on-tertiary: "#07305F"
    background: "#0F1511"
    on-background: "#DEE4DD"
    surface: "#0F1511"
    surface-container-low: "#171D19"
    surface-container: "#1B211D"
    surface-container-high: "#252B27"
    on-surface: "#DEE4DD"
    on-surface-variant: "#D2C5B3"
    outline: "#9B8F7F"
    outline-variant: "#4E4638"
    error: "#FFB4AB"
    on-error: "#690005"
    scrim: "#000000"
```

## Typography

**Cinzel** anchors the game wordmark, primary menu items, and character names with classic, weathered authority. **Commissioner** handles character classes, subtle hints, and secondary controls, while **Source Code Pro** is reserved for build version numbers and technical metadata.

```yaml
typography:
  display-lg:
    fontFamily: "Cinzel"
    fontSize: 64px
    fontWeight: 700
    lineHeight: 68px
    letterSpacing: 6px
  display-lg-mobile:
    fontFamily: "Cinzel"
    fontSize: 32px
    fontWeight: 700
    lineHeight: 36px
    letterSpacing: 3px
  headline-lg:
    fontFamily: "Cinzel"
    fontSize: 28px
    fontWeight: 600
    lineHeight: 34px
    letterSpacing: 2px
  headline-md:
    fontFamily: "Cinzel"
    fontSize: 22px
    fontWeight: 600
    lineHeight: 28px
    letterSpacing: 1.5px
  title-md:
    fontFamily: "Cinzel"
    fontSize: 18px
    fontWeight: 500
    lineHeight: 24px
    letterSpacing: 1.5px
  body-md:
    fontFamily: "Commissioner"
    fontSize: 14px
    fontWeight: 400
    lineHeight: 20px
    letterSpacing: 0.25px
  label-lg:
    fontFamily: "Commissioner"
    fontSize: 13px
    fontWeight: 500
    lineHeight: 18px
    letterSpacing: 1px
  label-sm:
    fontFamily: "Source Code Pro"
    fontSize: 11px
    fontWeight: 400
    lineHeight: 16px
    letterSpacing: 0.5px
```

## Layout & Spacing

The desktop 16:9 layout uses an asymmetric two-zone composition over a full-bleed 100% static environment:
- **Left Anchor (Title & Menu):** Safe-area inset (`56px` horizontal, `48px` vertical) containing the upper-left game wordmark and lower-left vertical navigation stack.
- **Right Stage (Character Preview):** Open negative space over the coastal terrain where the full-body character stands unframed, flanked by minimal previous/next controls and a grounded name label underneath.

```yaml
spacing:
  gutter-xs: 4px
  gutter-sm: 8px
  gutter-md: 16px
  gutter-lg: 24px
  gutter-xl: 32px
  section: 48px
  page-margin: 56px
```

## Elevation & Depth

Hierarchy relies on atmospheric contrast rather than boxed containers or drop-shadowed cards. A soft, wide left-edge translucent gradient (`from-dark-surface/75 via-dark-surface/35 to-transparent`) separates the title and menu from the bright coastal sky. Active menu items use a delicate horizontal gradient wash fading rightward to transparent, paired with subtle text shadows for crisp legibility.

## Shapes

UI shapes are minimal and sharp-to-soft: hairline dividers (`1px`), subtle gradient selection bars with zero or minimal rounding, and clean circular or unboxed hit targets for character switching.

```yaml
rounded:
  none: 0px
  sm: 2px
  DEFAULT: 4px
  md: 8px
  full: 9999px
```

## Motion & Micro-interaction

Interactions are lightweight and immediate—optimized for desktop and low-end Android devices alike. Only `opacity`, `transform`, and color transitions are used; no continuous background animations, parallax, or heavy blur effects.

```yaml
motion:
  state-change:
    duration: 150ms
    delay: 0ms
    timingFunction: ease-out
  character-swap:
    duration: 220ms
    delay: 0ms
    timingFunction: cubic-bezier(0.2, 0, 0, 1)
```

## Voice & Content Strategy

Copy is sparse, evocative, and functional. Menu options use Title Case (`Continue`, `New Game`, `Character`, `Settings`, `Exit`). Character readouts show only the character's name and archetype (`Torin` / `Woodland Ranger`)—never lore paragraphs, stat bars, or cluttered badges.

## Components

Component implementations live as individual HTML sticker sheet files in
`components/`. Each file contains the canonical, styled HTML components with
`<!-- COMPONENT: name -->` comment markers. Read each file before use.

- **Button** → `@components/button.html` — `button-primary`, `button-icon`, `button-with-icon`
- **Typography** → `@components/typography.html` — `typography-display`, `typography-body`, `typography-label`
