//! Static floor plan only. Doors, contacts and objectives remain live overlays.
use crate::Scene;

#[derive(Debug, Clone)]
pub struct Layout {
    pub width: usize,
    pub height: usize,
    /// Left, top, width, height in map tiles. Scene::decode bounds each axis at 512.
    pub floors: Vec<[u16; 4]>,
}

impl Scene {
    pub fn minimap(&self) -> &Layout {
        self.layout.get_or_init(|| {
            let mut floors: Vec<[u16; 4]> = Vec::new();
            // Join runs only at the same column, width and immediately preceding row.
            let mut previous = vec![None::<usize>; self.width];
            for (row, cells) in self.cells.chunks_exact(self.width).enumerate() {
                let mut x = 0;
                while x < cells.len() {
                    if cells[x].tile != 0 {
                        x += 1;
                        continue;
                    }
                    let start = x;
                    while x < cells.len() && cells[x].tile == 0 {
                        x += 1;
                    }
                    let width = (x - start) as u16;
                    if let Some(i) = previous[start] {
                        let rect = &mut floors[i];
                        if rect[2] == width && rect[1] + rect[3] == row as u16 {
                            rect[3] += 1;
                            continue;
                        }
                    }
                    previous[start] = Some(floors.len());
                    floors.push([start as u16, row as u16, width, 1]);
                }
            }
            Layout { width: self.width, height: self.height, floors }
        })
    }

    /// Android Bitmap input: dimensions followed by one unscaled ARGB pixel per tile.
    pub fn write_minimap(&self, pixels: &mut [i32]) -> Option<usize> {
        let size = 2 + self.width * self.height;
        let pixels = pixels.get_mut(..size)?;
        pixels[0] = self.width as i32;
        pixels[1] = self.height as i32;
        pixels[2..].fill(0xff202930u32 as i32);
        for &[x, y, w, h] in &self.minimap().floors {
            for row in y..y + h {
                let start = 2 + row as usize * self.width + x as usize;
                pixels[start..start + w as usize].fill(0xff65717au32 as i32);
            }
        }
        Some(size)
    }
}
