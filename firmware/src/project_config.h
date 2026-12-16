/*
 * Module: project_config.h
 * Target: ATmega328P
 *
 * Description:
 * Central configuration file.
 *
 * All shared hardware and project settings
 * are maintained here.
 */

#ifndef PROJECT_CONFIG_H
#define PROJECT_CONFIG_H


// ============================================
// CPU CONFIGURATION
// ============================================

/*
 * F_CPU is supplied by the Makefile.
 *
 * Do not define it again in this file.
 */
#ifndef F_CPU
#error "F_CPU must be defined in the Makefile"
#endif


// ============================================
// UART CONFIGURATION
// ============================================

#define UART_BAUD_RATE       500000UL

#define UART_RX_BUFFER_SIZE  64U

#define COMMAND_BUFFER_SIZE  32U


// ============================================
// ADC CONFIGURATION
// ============================================

/*
 * ADC resolution: 10 bits
 * ADC input: ADC0 (Arduino A0)
 * Reference: AVCC
 */
#define ADC_RESOLUTION_BITS  10U

#define ADC_MAX_VALUE        1023U

/*
 * ADC prescaler:
 * 16 MHz / 128 = 125 kHz
 */
#define ADC_PRESCALER        128UL
/*
 * ADC reference voltage.
 *
 * Unit: millivolts.
 *
 * 5000 mV = nominal 5 V reference.
 */
#define ADC_REFERENCE_MV 5000U


// ============================================
// ACQUISITION CONFIGURATION
// ============================================

/*
 * Maximum sample storage capacity.
 *
 * Each sample is stored in uint16_t.
 * 500 samples = 1000 bytes of SRAM.
 */
#define ADC_BUFFER_SIZE      500U

/*
 * Initial sampling frequency target.
 *
 * This is a design target, not a permanently
 * fixed sampling frequency.
 */
#define INITIAL_SAMPLE_RATE  8000UL


#endif/*
 * Bare-Metal Digital Oscilloscope
 * Module: project_config.h
 * Target: ATmega328P
 *
 * Description:
 * Central configuration file.
 *
 * All shared hardware and project settings
 * are maintained here.
 */

#ifndef PROJECT_CONFIG_H
#define PROJECT_CONFIG_H


// ============================================
// CPU CONFIGURATION
// ============================================

/*
 * F_CPU is supplied by the Makefile.
 *
 * Do not define it again in this file.
 */
#ifndef F_CPU
#error "F_CPU must be defined in the Makefile"
#endif


// ============================================
// UART CONFIGURATION
// ============================================

#define UART_BAUD_RATE       500000UL

#define UART_RX_BUFFER_SIZE  64U

#define COMMAND_BUFFER_SIZE  32U


// ============================================
// ADC CONFIGURATION
// ============================================

/*
 * ADC resolution: 10 bits
 * ADC input: ADC0 (Arduino A0)
 * Reference: AVCC
 */
#define ADC_RESOLUTION_BITS  10U

#define ADC_MAX_VALUE        1023U

/*
 * ADC prescaler:
 * 16 MHz / 128 = 125 kHz
 */
#define ADC_PRESCALER        128UL

/*
 * Nominal ADC reference voltage.
 *
 * Unit: millivolts.
 *
 * 5000 mV = 5 V.
 *
 * This should eventually be replaced with
 * the calibrated AVCC reference voltage.
 */
#define ADC_REFERENCE_MV 5000U


// ============================================
// ACQUISITION CONFIGURATION
// ============================================

/*
 * Initial sample storage capacity.
 *
 * Each sample is stored in uint16_t.
 * 256 samples = 512 bytes of SRAM.
 */
#define ADC_BUFFER_SIZE 500U

/*
 * Initial sampling frequency target.
 *
 * This is a design target, not a permanently
 * fixed sampling frequency.
 */
#define INITIAL_SAMPLE_RATE  8000UL


#endif