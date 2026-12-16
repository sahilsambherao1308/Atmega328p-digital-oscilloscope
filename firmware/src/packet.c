/*
 * Module: packet.c
 * Target: ATmega328P
 *
 * Description:
 * Binary packet construction and transmission.
 *
 * Packet format:
 *
 * SYNC                 2 bytes
 * VERSION              1 byte
 * PACKET TYPE          1 byte
 * SEQUENCE NUMBER      2 bytes
 * SAMPLE COUNT         2 bytes
 * SAMPLE INTERVAL      4 bytes
 * REFERENCE VOLTAGE    2 bytes
 * ADC SAMPLE DATA      2*N bytes
 * CRC-16               2 bytes
 */

#include <stdint.h>
#include <limits.h>

#include "project_config.h"
#include "packet.h"
#include "buffer.h"
#include "timer.h"
#include "uart.h"


// ============================================
// PACKET CONSTANTS
// ============================================

#define PACKET_SYNC_1       0xA5U
#define PACKET_SYNC_2       0x5AU

#define PACKET_VERSION      0x01U

#define PACKET_TYPE_CAPTURE 0x01U


// ============================================
// CRC-16 CONFIGURATION
// ============================================

#define CRC16_INITIAL_VALUE 0xFFFFU

#define CRC16_POLYNOMIAL    0x1021U


// ============================================
// CRC-16 UPDATE FUNCTION
// ============================================

/*
 * CRC-16/CCITT-FALSE.
 *
 * Parameters:
 *
 * Width       = 16
 * Polynomial  = 0x1021
 * Initial     = 0xFFFF
 * RefIn       = false
 * RefOut      = false
 * XorOut      = 0x0000
 *
 * Updates the CRC using one byte.
 */

static uint16_t crc16_update(
    uint16_t crc,
    uint8_t data)
{
    crc ^= ((uint16_t)data << 8);


    for (uint8_t bit = 0; bit < 8; bit++)
    {
        if (crc & 0x8000U)
        {
            crc = (crc << 1) ^ CRC16_POLYNOMIAL;
        }
        else
        {
            crc <<= 1;
        }
    }

    return crc;
}


// ============================================
// TRANSMIT BYTE AND UPDATE CRC
// ============================================

/*
 * Transmits one byte and includes it
 * in the running CRC calculation.
 */

static void packet_send_crc_byte(
    uint8_t data,
    uint16_t *crc)
{
    uart_transmit(data);

    *crc = crc16_update(*crc, data);
}


// ============================================
// TRANSMIT 16-BIT INTEGER
// ============================================

/*
 * Little-endian transmission.
 *
 * Lower byte first.
 * Upper byte second.
 */

static void packet_send_uint16(
    uint16_t value,
    uint16_t *crc)
{
    uint8_t low_byte =
        (uint8_t)(value & 0xFFU);

    uint8_t high_byte =
        (uint8_t)(value >> 8);


    packet_send_crc_byte(low_byte, crc);

    packet_send_crc_byte(high_byte, crc);
}


// ============================================
// TRANSMIT 32-BIT INTEGER
// ============================================

/*
 * Little-endian transmission.
 *
 * Byte 0 first.
 * Byte 3 last.
 */

static void packet_send_uint32(
    uint32_t value,
    uint16_t *crc)
{
    for (uint8_t i = 0; i < 4; i++)
    {
        uint8_t current_byte =
            (uint8_t)(value >> (8U * i));

        packet_send_crc_byte(current_byte, crc);
    }
}


// ============================================
// CALCULATE ACTUAL SAMPLE INTERVAL
// ============================================

/*
 * Calculate the actual timer interval in nanoseconds.
 *
 * Timer1 stores:
 *
 * Number of ticks = OCR1A + 1
 *
 * The timer driver reports the complete period
 * in CPU clock cycles, including its prescaler.
 *
 * Time in seconds = CPU cycles / F_CPU.
 *
 * Time in nanoseconds =
 * CPU cycles * 1,000,000,000 / F_CPU.
 */

static uint32_t packet_get_sample_interval_ns(void)
{
    uint32_t period_cpu_cycles =
        timer1_get_period_cpu_cycles();


    if (period_cpu_cycles == 0)
    {
        return 0;
    }


    uint64_t interval_ns =
        ((uint64_t)period_cpu_cycles * 1000000000ULL
         + (F_CPU / 2UL)) / F_CPU;


    if (interval_ns > UINT32_MAX)
    {
        return 0;
    }


    return (uint32_t)interval_ns;
}


// ============================================
// SEND CRC FIELD
// ============================================

/*
 * CRC is transmitted little-endian:
 *
 * Lower CRC byte first.
 * Upper CRC byte second.
 *
 * CRC bytes are not included in their own CRC.
 */

static void packet_send_crc(uint16_t crc)
{
    uart_transmit((uint8_t)(crc & 0xFFU));

    uart_transmit((uint8_t)(crc >> 8));
}


// ============================================
// MAIN PACKET TRANSMISSION FUNCTION
// ============================================

packet_status_t packet_send_capture(
    uint16_t sequence_number)
{
    uint16_t sample_count;

    uint16_t sample_value;

    uint16_t crc = CRC16_INITIAL_VALUE;

    uint32_t sample_interval_ns;


    // ========================================
    // STEP 1: VALIDATE CAPTURE DATA
    // ========================================

    sample_count = sample_buffer_count();

    if (sample_count == 0 ||
    sample_count > ADC_BUFFER_SIZE)
    {
        return PACKET_STATUS_NO_SAMPLES;
    }


    /*
     * Obtain actual programmed timer interval.
     */
    sample_interval_ns = packet_get_sample_interval_ns();


    if (sample_interval_ns == 0)
    {
        return PACKET_STATUS_INVALID_INTERVAL;
    }


    // ========================================
    // STEP 2: TRANSMIT SYNCHRONIZATION BYTES
    // ========================================

    /*
     * SYNC bytes are excluded from CRC.
     */

    uart_transmit(PACKET_SYNC_1);

    uart_transmit(PACKET_SYNC_2);


    // ========================================
    // STEP 3: TRANSMIT HEADER
    // ========================================

    /*
     * VERSION
     */
    packet_send_crc_byte(PACKET_VERSION, &crc);


    /*
     * PACKET TYPE
     */
    packet_send_crc_byte(PACKET_TYPE_CAPTURE, &crc);


    /*
     * SEQUENCE NUMBER
     */
    packet_send_uint16(sequence_number, &crc);


    /*
     * SAMPLE COUNT
     */
    packet_send_uint16(sample_count, &crc);


    /*
     * SAMPLE INTERVAL IN NANOSECONDS
     */
    packet_send_uint32(sample_interval_ns, &crc);


    /*
     * REFERENCE VOLTAGE IN MILLIVOLTS
     */
    packet_send_uint16(ADC_REFERENCE_MV, &crc);


    // ========================================
    // STEP 4: TRANSMIT ADC SAMPLE DATA
    // ========================================

    for (uint16_t index = 0;
         index < sample_count;
         index++)
    {
        /*
         * Read previously captured ADC sample.
         *
         * No new ADC conversion is performed.
         */
        if (!sample_buffer_read(index, &sample_value))
        {
            return PACKET_STATUS_BUFFER_READ_ERROR;
        }


        /*
         * Each ADC reading is transmitted
         * as a 16-bit little-endian integer.
         */
        packet_send_uint16(sample_value, &crc);
    }


    // ========================================
    // STEP 5: TRANSMIT CRC-16
    // ========================================

    packet_send_crc(crc);


    return PACKET_STATUS_OK;
}