#pragma once
#include <algorithm>
#include <cctype>
#include <stdexcept>
#include <string>

inline void ValidateUserFileName(const std::string& name) {
    if (name.empty() || name.size() > 120 || name.back() == '.' || name.back() == ' ' ||
        std::any_of(name.begin(), name.end(), [](unsigned char ch) {
            return ch < 32 || std::string("<>:\"/\\|?*").find(ch) != std::string::npos;
        })) throw std::invalid_argument("ルート名は有効なファイル名である必要があり、パスや特殊文字を含められません");
    auto stem = name.substr(0, name.find('.'));
    std::transform(stem.begin(), stem.end(), stem.begin(), [](unsigned char ch) { return static_cast<char>(std::toupper(ch)); });
    if (stem == "CON" || stem == "PRN" || stem == "AUX" || stem == "NUL" ||
        (stem.size() == 4 && (stem.starts_with("COM") || stem.starts_with("LPT")) && stem[3] >= '1' && stem[3] <= '9'))
        throw std::invalid_argument("ルート名に Windows の予約デバイス名は使用できません");
}
