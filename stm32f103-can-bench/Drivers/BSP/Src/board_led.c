#include "board_led.h"
#include "main.h"

static const uint16_t s_rgb_pins[BOARD_RGB_CHANNEL_COUNT] = {
    [BOARD_RGB_RED] = GPIO_PIN_5,
    [BOARD_RGB_GREEN] = GPIO_PIN_0,
    [BOARD_RGB_BLUE] = GPIO_PIN_1
};

/**
 * @brief Drive the active-low RGB outputs on GPIOB.
 * @param channel Board RGB channel. Other values select all channels.
 * @param enabled True to drive the selected output low.
 * @retval None
 */
void board_led_rgb_write(int channel, bool enabled) {
    uint16_t pins = GPIO_PIN_5 | GPIO_PIN_0 | GPIO_PIN_1;

    if (channel >= 0 && channel < BOARD_RGB_CHANNEL_COUNT) {
        pins = s_rgb_pins[channel];
    }

    HAL_GPIO_WritePin(GPIOB, pins, enabled ? GPIO_PIN_RESET : GPIO_PIN_SET);
}
