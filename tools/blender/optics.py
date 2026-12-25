"""The colour of skin from its two pigments, melanin in the epidermis and blood in the dermis.

    python optics.py        prints the constants of skin.gdshader and how far they are from the full calculation

Light passes the epidermis, is scattered in the dermis and comes back through it. All coefficients are per centimetre, wavelengths in nanometres.
Sources: S. L. Jacques, Skin Optics, 1998 (omlc.org/news/jan98/skinoptics.html): melanosomes, their share of the epidermis from 1.3 % in light to 43 % in dark
skin, 60 micrometres of epidermis, the bloodless baseline. S. Prahl, omlc.org/spectra/hemoglobin/summary.html: haemoglobin. J. Biomed. Opt. 25 (2020) 085003
(PMC7443711): scattering of both layers, 0.2 to 7 % blood. Reflectance: S. T. Flock et al., IEEE Trans. Biomed. Eng. 36 (1989) 1162, diffusion theory.
Colour matching: C. Wyman, P. Sloan and P. Shirley, J. Computer Graphics Techniques 2 (2013) 2.
"""
import numpy as np

WAVES = np.arange(400, 701, 10.)
OXY = np.array([266232, 466840, 480360, 246072, 102580, 62816, 44480, 33209, 26629, 23684, 20933, 20035, 24202, 39957, 53236, 43016, 32613, 44496, 50104, 14401, 3200, 1506, 942, 610, 442, 368, 320, 294, 278, 276, 290])
DEOXY = np.array([223296, 303956, 407560, 528600, 413280, 103292, 23389, 16156, 14550, 16684, 20862, 25774, 31590, 39036, 46592, 53412, 53788, 45072, 37020, 28324, 14677, 9444, 6510, 5149, 4345, 3750, 3227, 2795, 2408, 2052, 1794])
EPIDERMIS = .006        # cm
SATURATION = .75        # share of the haemoglobin that carries oxygen, between arteries (.97) and veins (.6 to .7)
MISMATCH = 2.94         # (1 + r) / (1 - r) for the light that the surface of skin (n = 1.4) throws back inside, r = .49


def reflectance(melanin, blood):
    """The share of light that comes back at each wavelength. Both arguments are shares of volume."""
    baseline = .244 + 85.3 * np.exp(-(WAVES - 154) / 66.2)
    haemoglobin = 2.303 * 150 / 64500 * (SATURATION * OXY + (1 - SATURATION) * DEOXY)
    above = melanin * 6.6e11 * WAVES ** -3.33 + (1 - melanin) * baseline
    below = blood * haemoglobin + (1 - blood) * baseline
    scatter = 45.3 * (WAVES / 500) ** -1.292
    albedo = scatter / (scatter + below)
    dermis = albedo / (1 + 2 * MISMATCH * (1 - albedo) + (1 + 2 * MISMATCH / 3) * np.sqrt(3 * (1 - albedo)))
    # The epidermis is a thin layer on it that absorbs and scatters (P. Kubelka, J. Opt. Soc. Am. 38 (1948) 448), with the usual K = 2 a and S = 3/4 s.
    absorbs, scatters = 2 * above, .75 * 68.7 * (WAVES / 500) ** -1.16
    a = 1 + absorbs / scatters
    b = np.sqrt(a * a - 1)
    coth = 1 / np.tanh(b * scatters * EPIDERMIS)
    return (1 - dermis * (a - b * coth)) / (a - dermis + b * coth)


def linear(spectrum):
    """Linear sRGB of a reflectance, 1 for a white surface."""
    def lobe(middle, left, right):
        return np.exp(-.5 * ((WAVES - middle) / np.where(WAVES < middle, left, right)) ** 2)
    xyz = np.stack((1.056 * lobe(599.8, 37.9, 31.0) + .362 * lobe(442.0, 16.0, 26.7) - .065 * lobe(501.1, 20.4, 26.2),
                    .821 * lobe(568.8, 46.9, 40.5) + .286 * lobe(530.9, 16.3, 31.1), 1.217 * lobe(437.0, 11.8, 36.0) + .681 * lobe(459.0, 26.0, 13.8)))
    to_rgb = np.array([[3.2406, -1.5372, -.4986], [-.9689, 1.8758, .0415], [.0557, -.2040, 1.0570]])
    seen = lambda s: to_rgb @ (xyz @ s * np.array([.9505, 1, 1.089]) / xyz.sum(1))
    return seen(spectrum) / seen(np.ones(len(WAVES)))


def pigments():
    """The law of Beer and Lambert for three colours instead of a spectrum: -log(colour) = bare + sqrt(melanin) * a + sqrt(blood) * b (Tsumura et
    al., J. Opt. Soc. Am. A 16 (1999) 2169, take skin apart in the same way). The root, because within a wide band the strongest wavelengths go first. Least
    squares over the whole range, up to the blood of the lips. Returns bare, a, b and the largest error."""
    grid = [(m, b) for m in (.013, .03, .06, .11, .16, .25, .35, .43) for b in (.002, .01, .02, .04, .07, .14, .28)]
    colours = np.array([np.clip(linear(reflectance(m, b)), 1e-4, 1) for m, b in grid])
    terms = np.array([(1, np.sqrt(m), np.sqrt(b)) for m, b in grid])
    found = np.linalg.lstsq(terms * np.sqrt(colours.mean(1))[:, None], -np.log(colours) * np.sqrt(colours.mean(1))[:, None], rcond=None)[0]
    return *found, np.abs(np.exp(-terms @ found) - colours).max()


if __name__ == "__main__":
    bare, melanin, blood, error = pigments()
    for name, x in (("bare", bare), ("melanin", melanin), ("blood", blood)):
        print(f"{name:8} vec3({', '.join(f'{v:.3f}' for v in x)})")
    print(f"largest error {error:.3f} of a white surface")
