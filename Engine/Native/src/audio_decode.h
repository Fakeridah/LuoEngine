#pragma once
#include <vector>
bool LuoDecodeAudioFile(const wchar_t* path, std::vector<float>& samples, int& channels, int& rate);
