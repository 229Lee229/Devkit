# STM32F103 CAN 台架实验

用一块 STM32F103ZET6 开发板和 USB-CAN 适配器，模拟车身控制器的左右灯输出。电脑发送经典 CAN 指令，板上两路 RGB 通道模拟左右灯。板子以状态帧回报模式、有效性和实时输出。实验面向自有台架，ID 和数据格式是本项目约定。

从内部回环开始，再接外部总线，最后验证闪烁、命令续期和 1500 ms 超时。可以先在电脑上运行纯 C 状态机示例，再把同一份逻辑接进 STM32 HAL 和 RT-Thread。

## 1. 先在电脑上运行状态机

在本教程目录打开终端，使用支持 C99 的 C 编译器。也可以只检出 Devkit 仓库中的这个目录。

```sh
git clone --depth 1 --filter=blob:none --sparse https://github.com/229Lee229/Devkit.git
cd Devkit
git sparse-checkout set stm32f103-can-bench
cd stm32f103-can-bench
```

示例使用 [can_bench.c](User/CanBench/Src/can_bench.c) 和 [host_can_bench.c](examples/host_can_bench.c)。

```sh
cc -std=c99 -Wall -Wextra -Werror -IUser/CanBench/Inc User/CanBench/Src/can_bench.c examples/host_can_bench.c -o can_bench_check
./can_bench_check
```

通过时输出 `CAN bench host checks passed.`。这组纯 C 检查已用 GCC 编译运行，固件集成也在 STM32F103ZET6 的完整 Keil 工程中构建通过，结果为 0 个错误和 2 个原有 RT-Thread 警告。第 5 节是实板待测的验收步骤。

## 2. 接入已有 STM32F103ZE 工程

参考环境为 STM32F103ZE、STM32CubeF1 HAL、RT-Thread 5.3.0 和 Keil MDK 5.42。编译器使用 ARM Compiler 5.06 update 7，启用 C99。已有工程应能正常完成时钟、HAL 和 RT-Thread 初始化，应用 `main()` 运行在线程上下文。

| 配置 | 需要的设置 |
| --- | --- |
| 系统时钟 | 参考板 8 MHz HSE 经 PLL ×9 得到 SYSCLK/HCLK 72 MHz，APB1 36 MHz，APB2 72 MHz。BSP 读取实际 PCLK1 计算 CAN 预分频。36 MHz 时预分频为 4，每位 18 个 TQ，对应 500 kbit/s |
| HAL | 工程目标定义 `USE_HAL_DRIVER`、`STM32F103xE`，在 `stm32f1xx_hal_conf.h` 中启用 `HAL_CAN_MODULE_ENABLED`，加入对应 HAL 版本的 `stm32f1xx_hal_can.c`。保留基工程正常工作的 RCC、GPIO、Cortex 和 HAL 时间基准 |
| RT-Thread | `RT_TICK_PER_SECOND=1000`，启用 `RT_USING_HEAP` 与 `RT_USING_SEMAPHORE`，调度器启动前初始化 RT-Thread 堆 |
| 包含目录 | 加入 `User/CanBench/Inc`、`Drivers/BSP/Inc`，保留 HAL、CMSIS 和 RT-Thread 原有包含路径 |
| GPIO | `main.h` 提供 STM32 HAL 头文件。RGB 驱动使用 GPIOB 的 PB5、PB0、PB1，低有效。先预置高电平，再配置为推挽输出 |
| CAN1 | [board_can.c](Drivers/BSP/Src/board_can.c) 打开时钟并把 CAN1 重映射到 PB8 RX、PB9 TX，使用 FIFO0 轮询接收。总线由 `can_bench` 任务独占，避免在 CubeMX 或其他任务中同时初始化 CAN1。此实验与 STM32F103 片内 USB 外设分开运行，板载 CP2104 调试串口是独立芯片 |

将以下源文件加入应用 Target。保留项目已有的启动文件、HAL 和 RT-Thread 端口。移植到其他板卡时，先核对收发器和 LED 引脚，再调整 CAN 与 LED 的 BSP。协议和状态机源码可以继续使用。

| 层 | 加入构建的源文件 | 对应头文件 |
| --- | --- | --- |
| 协议与状态机 | [can_bench.c](User/CanBench/Src/can_bench.c) | [can_bench.h](User/CanBench/Inc/can_bench.h) |
| RT-Thread 任务 | [can_bench_task.c](User/CanBench/Src/can_bench_task.c) | [can_bench_task.h](User/CanBench/Inc/can_bench_task.h) |
| CAN 板级驱动 | [board_can.c](Drivers/BSP/Src/board_can.c) | [board_can.h](Drivers/BSP/Inc/board_can.h) |
| RGB 板级驱动 | [board_led.c](Drivers/BSP/Src/board_led.c) | [board_led.h](Drivers/BSP/Inc/board_led.h) |

在 RT-Thread 的应用 `main()` 中保留本工程原有启动逻辑。若基工程的 `MX_GPIO_Init()` 已配置这三路 GPIO，核对它们上电为高即可。从 GPIO 初始化之后开始调用 `can_bench_task_start()`。

```c
#include "main.h"
#include "can_bench_task.h"

static void bench_rgb_gpio_init(void)
{
    GPIO_InitTypeDef gpio = {0};

    __HAL_RCC_GPIOB_CLK_ENABLE();
    gpio.Pin = GPIO_PIN_0 | GPIO_PIN_1 | GPIO_PIN_5;
    HAL_GPIO_WritePin(GPIOB, gpio.Pin, GPIO_PIN_SET);
    gpio.Mode = GPIO_MODE_OUTPUT_PP;
    gpio.Pull = GPIO_NOPULL;
    gpio.Speed = GPIO_SPEED_FREQ_LOW;
    HAL_GPIO_Init(GPIOB, &gpio);
}

int main(void)
{
    /* 在已有的 RT-Thread 应用入口中保留你的其他板级初始化。 */
    bench_rgb_gpio_init();

    if (can_bench_task_start() != 0)
    {
        Error_Handler(); /* 使用基工程的启动错误处理函数。 */
    }

    return 0;
}
```

任务栈为 1536 字节，优先级 10。它接管 CAN 后上报启动结果，随后在后台运行。烧录后用 SWD 看 `g_can_bench_task_stats.state` 和 `startup_hal_status`。

| 启动阶段 | 运行行为 | 判断依据 |
| --- | --- | --- |
| Silent Loopback | 内部发送 `0x201`、DLC 2、`A5 01`，在 20 ms 自检轮询窗口内检查收回的 ID、帧类型、DLC 和数据 | USB-CAN 上看不到自检帧。若状态为 `CAN_BENCH_TASK_LOOPBACK_FAILED`，先定位控制器内部 |
| Normal | 自检结束后重新初始化 CAN1，开始实时收发 | `CAN_BENCH_TASK_RUNNING` 表示内部自检和正常模式初始化通过。`CAN_BENCH_TASK_NORMAL_INIT_FAILED` 表示正常模式初始化阶段失败。外部收发由 USB-CAN 抓包确认 |

## 3. 接线和适配器设置

适用板卡为百问网 `100ASK_STM32F103 V1.2`。J17 是双针 CAN 接口，板端原理图第 8 页的 R73 为 120 Ω。

| 开发板 | USB-CAN |
| --- | --- |
| J17 第 2 脚 CANH | CANH |
| J17 第 1 脚 CANL | CANL |
| 板上明确标注的 GND | 若适配器说明要求共地，接适配器 CAN 侧参考地 |

1. 断电接线，确认 CANH 对 CANH、CANL 对 CANL。开发板走原有供电接口。
2. 确认总线两个端点各有 120 Ω。核对开发板 R73 实物，适配器端可启用它的内置终端。两端断电后量 CANH 到 CANL，两个 120 Ω 并联时应约为 60 Ω。
3. USB-CAN 软件设为 **经典 CAN、500 kbit/s、11 位标准数据帧、Normal 主动模式**，关闭 CAN FD、BRS 和仅监听。接收窗口显示时间戳、ID、DLC 和数据。
4. 开发板上电，观察正常模式下每约 100 ms 的 `0x181` 状态帧。

模拟左灯用软件通道 `BOARD_RGB_RED` 对应 PB5，模拟右灯用 `BOARD_RGB_GREEN` 对应 PB0。板上 RGB 是一个封装，两路亮时可能看到混色。原理图第 5 页标注 R/G/B 为 PB0/PB1/PB5，软件枚举 RED/GREEN/BLUE 的接线顺序为 PB5/PB0/PB1。首次单独发左、右命令时，用 GPIO 电平和实物发光分量确认映射。

## 4. 报文格式

| 方向 | 标准 ID | DLC | 字节顺序 | 时机 |
| --- | --- | --- | --- | --- |
| PC → 板 | `0x201` | 2 | `[seq, mode]` | 模式变化立即发，保持时每约 500 ms 刷新 |
| 板 → PC | `0x181` | 4 | `[mode, lastSeq, flags, statusSeq]` | 每约 100 ms |

| `mode` | 含义 | 输出 |
| --- | --- | --- |
| `00` | OFF | 左右熄灭 |
| `01` | 左转 | 左灯闪烁，右灯熄灭 |
| `02` | 右转 | 右灯闪烁，左灯熄灭 |
| `03` | 双闪 | 左右同步闪烁 |

- `seq` 由 PC 提供，推荐每条命令加一并按 8 位回绕。状态中的 `lastSeq` 回显最近有效命令的 `seq`。相同模式和序号的有效命令也会刷新有效期。
- `flags` bit 0 为命令有效，bit 1 为左灯亮，bit 2 为右灯亮。模式有效但处于灭相位时，`flags` 为 `01`。
- `statusSeq` 按 100 ms 上报时段从 `00` 递增，`FF` 后回到 `00`。邮箱拥堵或任务延迟时可能跳过上报时段。
- 切换到左转、右转或双闪时从亮相位开始，每 500 ms 切换亮灭。收到相同模式只续期，闪烁节拍继续运行。
- 距最近有效命令达到 1500 ms 时回到 OFF，左右熄灭，`flags=00`，保留 `lastSeq`。主动发送 OFF 时同样熄灯，但 `flags=01`。未收到过有效命令时，`lastSeq=00`。

## 5. 用 USB-CAN 验证七项行为

所有数据均为十六进制，`NN` 表示状态帧自己的序号。发帧时核对软件 ID 栏按十六进制解释。每项都可单独操作。

| 实验 | 电脑端发送或操作 | 板端预期 |
| --- | --- | --- |
| 1. 空闲 | 上电，保持接收 | `181 / DLC 4 / 00 00 00 NN`，左右灭 |
| 2. 左转 | `201 / DLC 2 / 10 01` | `01 10 03 NN` 到 `01 10 01 NN`，左亮后灭 |
| 3. 右转 | `201 / DLC 2 / 11 02` | `02 11 05 NN` 到 `02 11 01 NN`，右亮后灭 |
| 4. 双闪 | `201 / DLC 2 / 12 03` | `03 12 07 NN` 到 `03 12 01 NN`，左右同步亮灭 |
| 5. 主动 OFF | `201 / DLC 2 / 13 00` | `00 13 01 NN`，左右灭，命令有效 |
| 6. 非法帧 | 先送 `201 / DLC 2 / 20 01`。再分别送错误 ID `202 / DLC 2 / 21 02`、DLC 1 的 `201 / 22`、非法模式 `201 / DLC 2 / 23 04`，以及 ID 为 `201` 的远程帧或扩展帧 | 在原有效期内仍为 `01 20 … NN`，左灯按原节拍运行。无效帧不会刷新超时 |
| 7. 超时与恢复 | 每约 500 ms 发送 `201 / DLC 2 / 30 03`，确认持续双闪。停止周期发送，适配器仍保持 Normal、连接和终端 | 距最终有效命令约 1500 ms 时两路熄灭，状态变为 `00 30 00 NN`。恢复有效命令后重新进入相应模式 |

用最后一条有效命令作为计时起点。失效后 GPIO 会先在任务中更新，状态可能在接下来一个 100 ms 上报周期出现。测定时间和报文间隔时让目标连续运行，避免断点暂停任务。

| 现象 | 排查 |
| --- | --- |
| 内部回环失败 | 确认设备型号、时钟、HAL CAN 模块和 SWD 下的启动状态 |
| 回环通过但没有状态报文 | 检查线序、两端终端、波特率、适配器是否在主动模式，以及接收过滤 |
| 有状态报文但 `lastSeq` 不更新 | 检查标准帧、数据帧、ID `201`、DLC 2 和 `mode` 的取值 |
| `flags` 正确但灯光不符 | 检查 PB5/PB0 的实际电平、低有效和混色 |
| 状态帧间歇缺失 | 看 `g_can_bench_task_stats` 的 `tx_busy`、`tx_dropped_slots`、`bus_off`、`rx_overrun_events`。控制器邮箱接收提交时会增加 `tx_enqueued`，外部实际收到的帧以抓包为准 |

## 6. 顺着调用链读代码

1. 打开 [can_bench_task.c](User/CanBench/Src/can_bench_task.c)。从 `can_bench_task_start()` 看主线程怎样用信号量等启动结果，再看 `can_bench_loopback_self_test()` 发送和比较了什么。内部回环成功后重新调用 BSP 进入 Normal。
2. 打开 [board_can.c](Drivers/BSP/Src/board_can.c)。定位 GPIO 重映射、位定时、硬件过滤、发送邮箱与 FIFO0。说明为什么发送时的 `HAL_BUSY` 表示无空邮箱，而接收时的 `HAL_BUSY` 表示当前没有报文。
3. 回到任务的 `run_can_bench()`。每轮最多取 8 帧，再更新时间和 GPIO，处理状态上报，随后延迟 1 个 RT-Thread tick。BSP 在台架中全接收，应用按帧类型、ID、DLC 和模式校验。发送邮箱繁忙时，任务只在当前上报时段开始后的 20 ms 内尝试提交。
4. 打开 [can_bench.c](User/CanBench/Src/can_bench.c)。找 `can_bench_accept_command()`、`can_bench_update()` 与 `can_bench_encode_status()`。沿着最后有效命令时刻、闪烁起点和模式三个量，推导每次 GPIO 和状态帧的变化。
5. 打开 [board_led.c](Drivers/BSP/Src/board_led.c)。从 `set_rgb_outputs()` 查到两次 `board_led_rgb_write()`，再对应到 PB5 和 PB0 的实际电平。

### 固定输入推演

设 `t=0` 收到 `201 / DLC 2 / A0 01`，`t=400 ms` 收到同模式 `A1 01`。之后没有有效命令。下面是假设在该时刻编码状态帧时的结果。

| 时间 | 状态字节 | 推导 |
| --- | --- | --- |
| 0 ms | `01 A0 03 NN` | 左灯从亮相位开始 |
| 400 ms | `01 A1 03 NN` | 同模式续期，闪烁起点保持 |
| 500 ms | `01 A1 01 NN` | 首次进入灭相位 |
| 1000 ms | `01 A1 03 NN` | 左灯重新亮 |
| 1899 ms | `01 A1 01 NN` | 最后有效命令已经过 1499 ms，仍有效 |
| 1900 ms | `00 A1 00 NN` | 达到 1500 ms，回到 OFF |

### 自测题

1. 为什么 `01 A1 01 NN` 的模式仍为左转，而左灯是灭的？
2. 如果把同模式刷新间隔改为 400 ms，如何用日志确认续期没有重置闪烁相位？
3. `board_can_tx_enqueue()` 返回 `HAL_OK` 后，怎样确认报文已被适配器收到？
4. 在 1800 ms 发送非法模式，超时仍会在哪一刻发生？主动 OFF 和超时 OFF 在状态帧里如何区分？
5. 用无符号毫秒计数计算时间差时，为什么跨过 `UINT32_MAX` 后仍能测量短时间间隔？在 host 示例里找到对应输入。

核对答案时依次看 `flags` 的输出位、500 ms 首次灭灯时间、适配器时间戳、最后一条有效命令和 `uint32_t` 减法。先把每帧的四个字节手写出来，再运行示例或抓取实板数据对照。

### 台架通过后可以继续做的实验

- 加入无关标准 ID 报文，比较全接收后软件判定和硬件 ID 过滤对接收负载的影响。记录 FIFO 溢出和状态帧间隔。
- 对照轮询接收和 RX 中断通知任务两种实现。测量命令到 GPIO 的延时，并让任务继续拥有状态机。
- 在自有台架上记录没有其他节点应答时的错误计数、发送邮箱和 Bus-Off 行为，再比较恢复后的帧序列。

接线参考百问网 `100ASK_STM32F103 V1.2` 原理图。第 2 页为 MCU 引脚，第 5 页为 RGB，第 8 页为 CAN 收发器、J17 和 R73。[百问网 STM32F103 Pro 开发板资料](https://download.100ask.net/boards/St/100ask_stm32f103_Pro/index.html)
