#ifndef BOARD_LED_H
#define BOARD_LED_H

#include <stdbool.h>

enum {
    BOARD_RGB_RED,
    BOARD_RGB_GREEN,
    BOARD_RGB_BLUE,
    BOARD_RGB_CHANNEL_COUNT
};

/**
 * @brief Set the output of one RGB channel or all channels.
 * @param channel Board RGB channel. Other values select all channels.
 * @param enabled True to turn on the selected output.
 * @retval None
 */
void board_led_rgb_write(int channel, bool enabled);

#endif /* BOARD_LED_H */
