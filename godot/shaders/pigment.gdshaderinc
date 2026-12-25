// The colour of skin with this much melanin in the epidermis and blood in the dermis, as shares of volume. The arguments are the roots of both. The numbers are
// what tools/blender/optics.py works out from the measured absorption and scattering of skin.
vec3 pigment(float melanin_root, float blood_root) {
	return exp(-vec3(-.015, .210, .468) - melanin_root * vec3(3.363, 3.848, 4.670) - blood_root * vec3(1.136, 2.006, .982));
}
