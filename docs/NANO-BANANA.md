# Nano Banana Pro için dört konuk

Öncelik ejderha ve tavşan. İlk turda her istemden bir çıktı yeterli. Dört farklı istem, dört PNG, toplam 32 poz. Her karakterin tüm pozlarını tek istekte üret. Ayrı ayrı üretmek yüzü ve oranları değiştirebilir.

| Dosya | Karakter | Kareler |
|---|---|---|
| dragon.png | Fıstık | Otur, kokla, şaşır, öne eğil, dört koşu pozu |
| rabbit.png | Tarçın | Bekle, şaşır, selamla, çömel, havalan, uç, in, toparlan |
| cat.png | Zeytin | Otur, bak, pusuya yat, hazırlan, sıçra, uzan, in, gururlan |
| raven.png | Çark | Tüne, eğil, kanatlan, havalan, üç uçuş pozu, kon |

## Ayarlar

- **2:1 yatay, 2048 × 1024 piksel**. Dört sütun ve iki satır. Her hücre 512 × 512. Hücre başına tek tam vücut, bütün uzuvlar ve aksesuarlar içeride.
- **Batch size 1** her farklı istem için. Araç ayrı istemleri toplu kabul ediyorsa dört istemi birlikte gönder. Aynı istemi çoğaltan batch seçeneğini artırma.
- Mümkünse gerçek alfa kanalı. Şeffaflık yoksa tek renk saf fuşya (#FF00FF). Sahte şeffaflık için dama deseni istemiyoruz.
- Orijinalleri **ref/originals/** altına yukarıdaki dosya adlarıyla bırak. Düzeltme veya elle kesme gerekmez. Bu klasör GitHub dışında tutulur.
- Gözle kontrol et. Her sırada dört poz olmalı. Pozlar soldan sağa, üst satırdan alt satıra ilerlemeli. Sağ ve sol kenarlardaki karakterler kesilmemeli.

## 1. Fıstık · dragon.png

```text
A single production-ready 2D animation sprite sheet, landscape 2048x1024, exactly four equal columns and two equal rows, eight separate full-body poses of the SAME tiny pistachio-green hatchling dragon. Character design: pear-shaped body, buttery belly, folded cinnamon bat wings, one chipped coral horn, stubby legs, heavy tadpole tail. Curious and a little clumsy. Warm Japanese storybook ink, dark plum contour, three-tone matte cel shading. Strong readable silhouette at 96 px. Always faces screen LEFT. Row one from left: sitting patiently with folded wings; nose forward sniffing a sleeping friend; startled ears and wings up; low crouch preparing to sprint. Row two is a seamless running cycle toward LEFT: left forepaw reaches in long stride, compressed contact all feet tucked, opposite extended stride with right forepaw forward and tail curling up, airborne passing pose with wings bouncing down. Match head size, markings and perspective across all eight. Each 512x512 cell has at least 48 px clear padding around the entire silhouette, feet at y=448 within each cell, horizontal center at x=256. Transparent background with clean alpha, or perfectly flat #FF00FF if transparency is unavailable. No scenery, floor, shadows, grid lines, words, labels, frames, duplicates, extra characters, shiny gradients, geometric decorations, loose particles, checkerboard, photography or watermark.
```

## 2. Tarçın · rabbit.png

```text
One landscape 2048x1024 2D game animation sheet. Invisible 4 columns x 2 rows of equal 512x512 cells, eight full-body poses of the same tiny cinnamon-and-cream lop rabbit facing LEFT. A cream heart-shaped muzzle, one ear upright and the other flopped, two small espresso eyes, muted sage linen neckerchief. Characterful ink and flat cut-paper gouache, soft-edged color blocks, strong dark outline and simple readable paws. Row one left to right: sitting quietly; head tilted, one ear snaps up in surprise; friendly one-paw greeting; compress down before a leap. Row two left to right: pushes off with hind feet; midair stretched forward with ears trailing to the right; lands front paws first; springs back to sitting, both ears still in motion. Keep the torso volume and ear markings identical. Center each complete pose at x=256 in its cell, grounded paws on the same baseline y=448, 48px margin on all sides. True transparent background or flat solid #FF00FF. Never draw a checkerboard, floor, shadows, borders, text, grid, other animals, glowing gradients, confetti, symmetrical geometry, stock photo or watermark.
```

## 3. Zeytin · cat.png

```text
Single landscape transparent PNG sprite sheet, resolution 2048x1024, strict invisible layout of 4 equal columns by 2 equal rows. Eight separate complete poses of one charcoal tuxedo kitten facing screen LEFT, ivory socks, a single black spot on the white muzzle, bright amber eyes and a tiny mustard bell on a petrol-blue collar. Mischievous angular retro comic brushwork, thick expressive contours, two flat shadow tones. Top row: seated with tail wrapped; head looking up at an imaginary toy; stalk with belly down; haunches raised and hind paws coiled. Bottom row: launching left; full flying stretch with toes spread; soft front-paw landing with arched spine; sitting very proud, eyes closed and tail curved. Same fur pattern, head size and collar in every pose. Each cell is 512x512 with center x=256 and floor baseline y=448. Leave 48px empty padding inside each cell even for the tail. True alpha, otherwise a solid #FF00FF matte. No floor, toy, shadows, other subjects, grid, frames, typography, checkerboard, glossy gradients, decorative geometry, particles or stock photography.
```

## 4. Çark · raven.png

```text
Landscape 2048x1024 transparent 2D sprite atlas, four equal columns by two equal rows, precisely eight isolated poses of a palm-sized wind-up mechanical raven. Same character every time, facing screen LEFT. Ink-blue enamel head, bronze folded wing feathers, one round amber glass eye, delicate brass key fixed to the back, slim copper feet. Small handcrafted steampunk tin toy, hand-painted dark outlines, simplified matte highlights. First row: perched upright on its own feet; curious deep bow; wings spreading to launch; upward takeoff. Second row: wings high at full extension; wings horizontal at mid-beat; wings sweeping down with feet tucked; landing with feet forward and wings up. Keep identity, key, markings, proportions and viewing angle unchanged. Each cell 512x512, center x=256, feet baseline y=448, minimum 48px empty space around all extremities. Alpha channel if supported, otherwise unbroken flat #FF00FF background. No perch, ground, scene, shadows, loose gears, letters, grid, dividers, checkerboard, neon glow, shiny gradients, particles, generic geometric patterns, stock photo or watermark.
```

