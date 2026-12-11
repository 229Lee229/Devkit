#ifndef BOARD_CAN_H
#define BOARD_CAN_H

#include <stdbool.h>
#include <stdint.h>

#include "stm32f1xx_hal.h"

typedef struct
{
    uint32_t id;
    bool extended;
    bool remote;
    uint8_t length;
    uint8_t data[8];
} board_can_frame_t;

typedef enum
{
    BOARD_CAN_MODE_NORMAL,
    BOARD_CAN_MODE_LOOPBACK,
    BOARD_CAN_MODE_SILENT
} board_can_mode_t;

typedef struct
{
    uint32_t id;
    uint32_t mask;
    bool extended;
} board_can_filter_t;

typedef struct
{
    uint8_t rx_pending;
    uint8_t rx_error_count;
    uint8_t tx_error_count;
    bool rx_overrun;
    bool error_warning;
    bool error_passive;
    bool bus_off;
} board_can_status_t;

/*
 * CAN1 on PB8/PB9, using FIFO0 for RX. Loopback stays inside the controller.
 * Silent mode listens without transmitting or acknowledging bus frames.
 * Use from one owning thread or serialize all calls. CAN1 and native USB
 * share packet RAM on STM32F103 and must not be enabled simultaneously.
 */
HAL_StatusTypeDef board_can_init(uint32_t bitrate, bool loopback);

/*
 * NULL accepts all IDs. Otherwise the frame format must match and mask bits
 * set to 1 must match the ID. Both data and remote frames can pass.
 */
HAL_StatusTypeDef board_can_init_ex(uint32_t bitrate, board_can_mode_t mode,
                                    const board_can_filter_t *filter);
HAL_StatusTypeDef board_can_deinit(void);

/* HAL_OK means accepted into a mailbox. HAL_BUSY means all mailboxes are full.
 * Silent mode returns HAL_ERROR. */
HAL_StatusTypeDef board_can_tx_enqueue(const board_can_frame_t *frame);

/* HAL_BUSY means no frame is waiting. Use the first length bytes of a data
 * frame. A remote frame only carries the requested length. */
HAL_StatusTypeDef board_can_try_receive(board_can_frame_t *frame);

/* Snapshot of hardware state. Overrun indicates one or more lost frames and
 * remains set until explicitly cleared. */
HAL_StatusTypeDef board_can_get_status(board_can_status_t *status);
HAL_StatusTypeDef board_can_clear_rx_overrun(void);

#endif /* BOARD_CAN_H */
