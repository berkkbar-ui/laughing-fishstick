// The colour of skin with this much melanin in the epidermis and blood in the dermis, as shares of volume. The arguments are the roots of both. The numbers are
// what tools/blender/optics.py works out from the measured absorption and scattering of skin.
vec3 pigment(float melanin_root, float blood_root) {
	return exp(-vec3(.032, .372, .568) - melanin_root * vec3(3.253, 3.638, 4.508) - blood_root * vec3(1.002, 1.178, .542));
}
