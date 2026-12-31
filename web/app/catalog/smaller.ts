const widest = 1600, largest = 700_000;   // the API takes up to 1,000,000 bytes

/** A photo as a JPEG small enough to keep. Drawing it again also leaves out where and when it was taken. */
export async function smaller(file: File): Promise<{ jpeg: Blob; width: number; height: number }> {
  const from = await createImageBitmap(file);
  for (let side = widest; ; side = Math.round(side * .75)) {
    const by = Math.min(1, side / Math.max(from.width, from.height));
    const canvas = document.createElement('canvas');
    [canvas.width, canvas.height] = [Math.max(1, Math.round(from.width * by)), Math.max(1, Math.round(from.height * by))];
    const draw = canvas.getContext('2d')!;
    draw.fillStyle = '#fff';
    draw.fillRect(0, 0, canvas.width, canvas.height);
    draw.drawImage(from, 0, 0, canvas.width, canvas.height);
    const jpeg = await new Promise<Blob | null>(done => canvas.toBlob(done, 'image/jpeg', .82));
    if (!jpeg) throw new Error('The browser can’t write this photo.');
    if (jpeg.size <= largest) return { jpeg, width: canvas.width, height: canvas.height };
  }
}
