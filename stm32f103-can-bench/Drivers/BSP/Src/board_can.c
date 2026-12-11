#include "board_can.h"

#define BOARD_CAN_BIT_QUANTA   18U
#define BOARD_CAN_MAX_BITRATE  1000000U
#define BOARD_CAN_STD_ID_MAX   0x7FFU
#define BOARD_CAN_EXT_ID_MAX   0x1FFFFFFFU

static CAN_HandleTypeDef board_can;
static bool board_can_running;

static void board_can_gpio_init(void)
{
    GPIO_InitTypeDef gpio = {0};

    __HAL_RCC_AFIO_CLK_ENABLE();
    __HAL_RCC_GPIOB_CLK_ENABLE();
    __HAL_AFIO_REMAP_CAN1_2();

    gpio.Pin = GPIO_PIN_8;
    gpio.Mode = GPIO_MODE_INPUT;
    gpio.Pull = GPIO_NOPULL;
    HAL_GPIO_Init(GPIOB, &gpio);

    gpio.Pin = GPIO_PIN_9;
    gpio.Mode = GPIO_MODE_AF_PP;
    gpio.Speed = GPIO_SPEED_FREQ_HIGH;
    HAL_GPIO_Init(GPIOB, &gpio);
}

HAL_StatusTypeDef board_can_init(uint32_t bitrate, bool loopback)
{
    return board_can_init_ex(bitrate,
                             loopback ? BOARD_CAN_MODE_LOOPBACK : BOARD_CAN_MODE_NORMAL,
                             NULL);
}

HAL_StatusTypeDef board_can_init_ex(uint32_t bitrate, board_can_mode_t mode,
                                    const board_can_filter_t *id_filter)
{
    CAN_FilterTypeDef filter = {0};
    HAL_StatusTypeDef status;
    uint32_t clock;
    uint32_t quanta_rate;
    uint32_t prescaler;
    uint32_t hal_mode;

    if (board_can_running || (RCC->APB1ENR & RCC_APB1ENR_USBEN) != 0U)
    {
        return HAL_BUSY;
    }
    if (bitrate == 0U || bitrate > BOARD_CAN_MAX_BITRATE)
    {
        return HAL_ERROR;
    }

    switch (mode)
    {
    case BOARD_CAN_MODE_NORMAL:
        hal_mode = CAN_MODE_NORMAL;
        break;
    case BOARD_CAN_MODE_LOOPBACK:
        hal_mode = CAN_MODE_SILENT_LOOPBACK;
        break;
    case BOARD_CAN_MODE_SILENT:
        hal_mode = CAN_MODE_SILENT;
        break;
    default:
        return HAL_ERROR;
    }

    /* 1 sync + 14 segment 1 + 3 segment 2; sample point is 83.3%. */
    clock = HAL_RCC_GetPCLK1Freq();
    quanta_rate = bitrate * BOARD_CAN_BIT_QUANTA;
    prescaler = clock / quanta_rate;
    if (prescaler == 0U || prescaler > 1024U || clock % quanta_rate != 0U)
    {
        return HAL_ERROR;
    }

    filter.FilterBank = 0U;
    filter.FilterMode = CAN_FILTERMODE_IDMASK;
    filter.FilterScale = CAN_FILTERSCALE_32BIT;
    filter.FilterFIFOAssignment = CAN_FILTER_FIFO0;
    filter.FilterActivation = CAN_FILTER_ENABLE;

    if (id_filter != NULL)
    {
        uint32_t id_limit = id_filter->extended ? BOARD_CAN_EXT_ID_MAX : BOARD_CAN_STD_ID_MAX;
        uint32_t id_shift = id_filter->extended ? CAN_RI0R_EXID_Pos : CAN_RI0R_STID_Pos;
        uint32_t filter_id;
        uint32_t filter_mask;

        if (id_filter->id > id_limit || id_filter->mask > id_limit)
        {
            return HAL_ERROR;
        }

        /* IDE must match; RTR is left unmasked. */
        filter_id = (id_filter->id << id_shift) | (id_filter->extended ? CAN_RI0R_IDE : 0U);
        filter_mask = (id_filter->mask << id_shift) | CAN_RI0R_IDE;
        filter.FilterIdHigh = filter_id >> 16U;
        filter.FilterIdLow = filter_id & 0xFFFFU;
        filter.FilterMaskIdHigh = filter_mask >> 16U;
        filter.FilterMaskIdLow = filter_mask & 0xFFFFU;
    }

    __HAL_RCC_CAN1_CLK_ENABLE();
    board_can_gpio_init();
    board_can.Instance = CAN1;
    board_can.Init.Prescaler = prescaler;
    board_can.Init.Mode = hal_mode;
    board_can.Init.SyncJumpWidth = CAN_SJW_1TQ;
    board_can.Init.TimeSeg1 = CAN_BS1_14TQ;
    board_can.Init.TimeSeg2 = CAN_BS2_3TQ;
    board_can.Init.TimeTriggeredMode = DISABLE;
    board_can.Init.AutoBusOff = ENABLE;
    board_can.Init.AutoWakeUp = DISABLE;
    board_can.Init.AutoRetransmission = ENABLE;
    board_can.Init.ReceiveFifoLocked = ENABLE;
    board_can.Init.TransmitFifoPriority = ENABLE;

    status = HAL_CAN_Init(&board_can);
    if (status == HAL_OK)
    {
        status = HAL_CAN_ConfigFilter(&board_can, &filter);
    }
    if (status == HAL_OK)
    {
        status = HAL_CAN_Start(&board_can);
    }
    if (status != HAL_OK)
    {
        (void)board_can_deinit();
        return status;
    }

    board_can_running = true;
    return HAL_OK;
}

HAL_StatusTypeDef board_can_deinit(void)
{
    HAL_StatusTypeDef status = HAL_OK;

    if (board_can.Instance != NULL)
    {
        status = HAL_CAN_DeInit(&board_can);
        __HAL_RCC_CAN1_FORCE_RESET();
        __HAL_RCC_CAN1_RELEASE_RESET();
        __HAL_RCC_CAN1_CLK_DISABLE();
        HAL_GPIO_DeInit(GPIOB, GPIO_PIN_8 | GPIO_PIN_9);
        board_can.Instance = NULL;
    }
    board_can_running = false;
    return status;
}

HAL_StatusTypeDef board_can_tx_enqueue(const board_can_frame_t *frame)
{
    CAN_TxHeaderTypeDef header = {0};
    uint8_t data[8] = {0};
    uint32_t mailbox;
    uint8_t index;

    if (!board_can_running || board_can.Init.Mode == CAN_MODE_SILENT ||
        frame == NULL || frame->length > sizeof(data) ||
        frame->id > (frame->extended ? BOARD_CAN_EXT_ID_MAX : BOARD_CAN_STD_ID_MAX))
    {
        return HAL_ERROR;
    }
    if (HAL_CAN_GetTxMailboxesFreeLevel(&board_can) == 0U)
    {
        return HAL_BUSY;
    }

    header.IDE = frame->extended ? CAN_ID_EXT : CAN_ID_STD;
    header.RTR = frame->remote ? CAN_RTR_REMOTE : CAN_RTR_DATA;
    header.DLC = frame->length;
    if (frame->extended)
    {
        header.ExtId = frame->id;
    }
    else
    {
        header.StdId = frame->id;
    }
    if (!frame->remote)
    {
        for (index = 0U; index < frame->length; ++index)
        {
            data[index] = frame->data[index];
        }
    }

    return HAL_CAN_AddTxMessage(&board_can, &header, data, &mailbox);
}

HAL_StatusTypeDef board_can_try_receive(board_can_frame_t *frame)
{
    const CAN_FIFOMailBox_TypeDef *mailbox;
    uint32_t id_register;
    uint32_t data_low;
    uint32_t data_high;
    uint8_t index;

    if (!board_can_running || frame == NULL)
    {
        return HAL_ERROR;
    }
    if ((board_can.Instance->RF0R & CAN_RF0R_FMP0) == 0U)
    {
        return HAL_BUSY;
    }

    mailbox = &board_can.Instance->sFIFOMailBox[0];
    id_register = mailbox->RIR;
    frame->extended = (id_register & CAN_RI0R_IDE) != 0U;
    frame->remote = (id_register & CAN_RI0R_RTR) != 0U;
    if (frame->extended)
    {
        frame->id = (id_register & (CAN_RI0R_STID | CAN_RI0R_EXID)) >> CAN_RI0R_EXID_Pos;
    }
    else
    {
        frame->id = (id_register & CAN_RI0R_STID) >> CAN_RI0R_STID_Pos;
    }
    frame->length = (uint8_t)((mailbox->RDTR & CAN_RDT0R_DLC) >> CAN_RDT0R_DLC_Pos);
    if (frame->length > sizeof(frame->data))
    {
        frame->length = (uint8_t)sizeof(frame->data);
    }

    data_low = mailbox->RDLR;
    data_high = mailbox->RDHR;
    for (index = 0U; index < 4U; ++index)
    {
        frame->data[index] = (uint8_t)(data_low >> (index * 8U));
        frame->data[index + 4U] = (uint8_t)(data_high >> (index * 8U));
    }

    /* Release FIFO0 without writing back its write-one-to-clear overrun bit. */
    board_can.Instance->RF0R = CAN_RF0R_RFOM0;
    return HAL_OK;
}

HAL_StatusTypeDef board_can_get_status(board_can_status_t *status)
{
    uint32_t error_status;
    uint32_t fifo_status;

    if (!board_can_running || status == NULL)
    {
        return HAL_ERROR;
    }

    error_status = board_can.Instance->ESR;
    fifo_status = board_can.Instance->RF0R;
    status->rx_pending = (uint8_t)(fifo_status & CAN_RF0R_FMP0);
    status->rx_error_count = (uint8_t)((error_status & CAN_ESR_REC) >> CAN_ESR_REC_Pos);
    status->tx_error_count = (uint8_t)((error_status & CAN_ESR_TEC) >> CAN_ESR_TEC_Pos);
    status->rx_overrun = (fifo_status & CAN_RF0R_FOVR0) != 0U;
    status->error_warning = (error_status & CAN_ESR_EWGF) != 0U;
    status->error_passive = (error_status & CAN_ESR_EPVF) != 0U;
    status->bus_off = (error_status & CAN_ESR_BOFF) != 0U;
    return HAL_OK;
}

HAL_StatusTypeDef board_can_clear_rx_overrun(void)
{
    if (!board_can_running)
    {
        return HAL_ERROR;
    }

    board_can.Instance->RF0R = CAN_RF0R_FOVR0;
    return HAL_OK;
}
